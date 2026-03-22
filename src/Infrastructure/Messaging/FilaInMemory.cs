namespace ArteEscala.Infrastructure.Messaging;

using System.Text.Json;
using System.Threading.Channels;
using ArteEscala.Domain.Entities;
using ArteEscala.Domain.Interfaces;
using Microsoft.Extensions.Logging;

/// <summary>
/// Implementação in-memory da fila de mensageria para desenvolvimento local.
/// 
/// Utiliza System.Threading.Channels como backbone — uma estrutura thread-safe
/// e de alta performance para o padrão produtor-consumidor no mesmo processo.
/// 
/// Características:
/// - BoundedChannel com limite de 50.000 mensagens (backpressure)
/// - Suporte a múltiplos produtores e consumidores
/// - Não persiste mensagens entre reinícios (intencional)
/// 
/// Ative com a configuração: "SQS:UseLocalQueue": true
/// </summary>
public sealed class FilaInMemory : IFilaMensageria
{
    private readonly Channel<MensagemWrapper> _channel;
    private readonly ILogger<FilaInMemory> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public FilaInMemory(ILogger<FilaInMemory> logger)
    {
        _logger = logger;
        _channel = Channel.CreateBounded<MensagemWrapper>(
            new BoundedChannelOptions(50_000)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = false,
                SingleWriter = false
            });

        _logger.LogInformation(
            "Fila in-memory inicializada (capacidade: 50.000 mensagens). " +
            "Para usar AWS SQS, configure 'SQS:UseLocalQueue': false");
    }

    public async Task EnviarAsync(
        MensagemConfirmacao mensagem,
        CancellationToken ct = default)
    {
        var wrapper = new MensagemWrapper
        {
            Body = JsonSerializer.Serialize(mensagem, JsonOptions),
            MessageId = Guid.NewGuid().ToString(),
            ReceiptHandle = Guid.NewGuid().ToString(),
            ReceiveCount = 0,
            Attributes = new Dictionary<string, string>
            {
                ["TraceParent"] = mensagem.TraceId ?? ""
            }
        };

        await _channel.Writer.WriteAsync(wrapper, ct);

        _logger.LogDebug(
            "Mensagem {MensagemId} enfileirada localmente",
            mensagem.Id);
    }

    public async Task EnviarEmLoteAsync(
        IReadOnlyList<MensagemConfirmacao> mensagens,
        CancellationToken ct = default)
    {
        foreach (var mensagem in mensagens)
        {
            await EnviarAsync(mensagem, ct);
        }

        _logger.LogDebug(
            "Lote de {Quantidade} mensagens enfileirado localmente",
            mensagens.Count);
    }

    public async Task<IReadOnlyList<MensagemRecebida>> ReceberAsync(
        int maxMensagens = 10,
        int waitTimeSeconds = 20,
        CancellationToken ct = default)
    {
        var resultado = new List<MensagemRecebida>();

        // Tenta ler a primeira mensagem com timeout (simula long polling)
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(waitTimeSeconds));

        try
        {
            // Aguarda a primeira mensagem
            if (await _channel.Reader.WaitToReadAsync(timeoutCts.Token))
            {
                // Lê até maxMensagens de forma não-bloqueante
                while (resultado.Count < maxMensagens &&
                       _channel.Reader.TryRead(out var wrapper))
                {
                    wrapper.ReceiveCount++;

                    var mensagem = JsonSerializer.Deserialize<MensagemConfirmacao>(
                        wrapper.Body, JsonOptions)!;

                    if (wrapper.Attributes.TryGetValue("TraceParent", out var trace))
                    {
                        mensagem.TraceId = trace;
                    }

                    resultado.Add(new MensagemRecebida
                    {
                        Mensagem = mensagem,
                        ReceiptHandle = wrapper.ReceiptHandle,
                        MessageId = wrapper.MessageId,
                        ApproximateReceiveCount = wrapper.ReceiveCount
                    });
                }
            }
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            // Timeout do long polling — retorna lista vazia (comportamento normal)
        }

        return resultado;
    }

    public Task ConfirmarProcessamentoAsync(
        string receiptHandle,
        CancellationToken ct = default)
    {
        // Na fila in-memory, a mensagem já foi removida do Channel ao ser lida.
        // Em uma implementação mais sofisticada, poderíamos manter um buffer
        // de mensagens "em voo" e devolvê-las ao channel se não confirmadas.
        _logger.LogDebug(
            "Processamento confirmado para handle {ReceiptHandle}",
            receiptHandle);

        return Task.CompletedTask;
    }

    /// <summary>Wrapper interno para simular atributos do SQS.</summary>
    private sealed class MensagemWrapper
    {
        public string Body { get; set; } = default!;
        public string MessageId { get; set; } = default!;
        public string ReceiptHandle { get; set; } = default!;
        public int ReceiveCount { get; set; }
        public Dictionary<string, string> Attributes { get; set; } = new();
    }
}
