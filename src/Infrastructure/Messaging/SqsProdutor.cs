namespace ArteEscala.Infrastructure.Messaging;

using System.Diagnostics;
using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using ArteEscala.Domain.Entities;
using ArteEscala.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

/// <summary>
/// Implementação do produtor de mensagens usando AWS SQS.
/// 
/// Responsabilidades:
/// - Serializar mensagens em JSON
/// - Enviar individualmente ou em lotes (batching)
/// - Propagar TraceId como atributo da mensagem para tracing distribuído
/// - Registrar métricas de envio
/// 
/// O SQS suporta no máximo 10 mensagens por batch.
/// Lotes maiores são divididos automaticamente.
/// </summary>
public sealed class SqsProdutor : IFilaMensageria
{
    private readonly IAmazonSQS _sqs;
    private readonly string _queueUrl;
    private readonly ILogger<SqsProdutor> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public SqsProdutor(
        IAmazonSQS sqs,
        IConfiguration config,
        ILogger<SqsProdutor> logger)
    {
        _sqs = sqs;
        _queueUrl = config["SQS:QueueUrl"]
            ?? throw new InvalidOperationException(
                "Configuração 'SQS:QueueUrl' não encontrada. " +
                "Verifique o appsettings.json ou variáveis de ambiente.");
        _logger = logger;
    }

    // ─── Capítulo 6.4 — Queue Depth no SQS ──────────────────────────────────
    // O SQS não expõe o número de mensagens de forma síncrona.
    // Para obter o valor real, seria necessário:
    //   await _sqs.GetQueueAttributesAsync(new GetQueueAttributesRequest
    //   {
    //       QueueUrl = _queueUrl,
    //       AttributeNames = ["ApproximateNumberOfMessages"]
    //   });
    //
    // Como ObservableGauge usa um callback síncrono, retornamos -1 para indicar
    // "não disponível de forma síncrona nesta implementação".
    // Em produção com SQS, a alternativa é um BackgroundService separado que
    // consulta o atributo periodicamente e armazena o último valor conhecido.
    /// <inheritdoc />
    public int TamanhoApproximado => -1;

    /// <inheritdoc />
    public async Task EnviarAsync(
        MensagemConfirmacao mensagem,
        CancellationToken ct = default)
    {
        var request = new SendMessageRequest
        {
            QueueUrl = _queueUrl,
            MessageBody = JsonSerializer.Serialize(mensagem, JsonOptions),
            MessageAttributes = CriarAtributos(mensagem)
        };

        var response = await _sqs.SendMessageAsync(request, ct);

        _logger.LogDebug(
            "Mensagem {MensagemId} enviada ao SQS. SQS MessageId={SqsMessageId}",
            mensagem.Id, response.MessageId);
    }

    /// <inheritdoc />
    public async Task EnviarEmLoteAsync(
        IReadOnlyList<MensagemConfirmacao> mensagens,
        CancellationToken ct = default)
    {
        if (mensagens.Count == 0) return;

        // SQS permite no máximo 10 mensagens por batch.
        // Dividimos o lote em chunks de 10.
        var chunks = mensagens
            .Select((m, i) => new { Mensagem = m, Index = i })
            .GroupBy(x => x.Index / 10)
            .Select(g => g.Select(x => x.Mensagem).ToList())
            .ToList();

        // Envia todos os chunks em paralelo com Task.WhenAll.
        // Um lote de 100 mensagens = 10 chunks; sequential levaria ~10x a latência
        // de rede de uma chamada SQS (~30-100ms). Paralelo reduz para ~1x.
        // IAmazonSQS é thread-safe: múltiplas chamadas simultâneas são seguras.
        var tasks = chunks.Select(chunk =>
        {
            var entries = chunk.Select((m, i) => new SendMessageBatchRequestEntry
            {
                Id = i.ToString(),
                MessageBody = JsonSerializer.Serialize(m, JsonOptions),
                MessageAttributes = CriarAtributos(m)
            }).ToList();

            return _sqs.SendMessageBatchAsync(
                new SendMessageBatchRequest
                {
                    QueueUrl = _queueUrl,
                    Entries = entries
                }, ct);
        });

        var respostas = await Task.WhenAll(tasks);

        var totalEnviadas = respostas.Sum(r => r.Successful.Count);
        var totalFalhas = respostas.Sum(r => r.Failed.Count);

        foreach (var falha in respostas.SelectMany(r => r.Failed))
        {
            _logger.LogError(
                "Falha ao enviar mensagem no batch. " +
                "EntryId={EntryId}, Code={Code}, Message={ErrorMessage}",
                falha.Id, falha.Code, falha.Message);
        }

        _logger.LogInformation(
            "Batch enviado: {Enviadas} mensagens com sucesso, {Falhas} falhas",
            totalEnviadas, totalFalhas);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MensagemRecebida>> ReceberAsync(
        int maxMensagens = 10,
        int waitTimeSeconds = 20,
        CancellationToken ct = default)
    {
        var response = await _sqs.ReceiveMessageAsync(
            new ReceiveMessageRequest
            {
                QueueUrl = _queueUrl,
                MaxNumberOfMessages = Math.Min(maxMensagens, 10),
                WaitTimeSeconds = waitTimeSeconds,
                VisibilityTimeout = 60,
                MessageAttributeNames = new List<string> { "All" },
                AttributeNames = new List<string> { "ApproximateReceiveCount" }
            }, ct);

        return response.Messages.Select(msg =>
        {
            var mensagem = JsonSerializer.Deserialize<MensagemConfirmacao>(
                msg.Body, JsonOptions)!;

            // Restaura o TraceId do produtor, se disponível
            if (msg.MessageAttributes.TryGetValue("TraceParent", out var traceAttr))
            {
                mensagem.TraceId = traceAttr.StringValue;
            }

            return new MensagemRecebida
            {
                Mensagem = mensagem,
                ReceiptHandle = msg.ReceiptHandle,
                MessageId = msg.MessageId,
                ApproximateReceiveCount = msg.Attributes
                    .TryGetValue("ApproximateReceiveCount", out var count)
                    ? int.Parse(count)
                    : 0
            };
        }).ToList();
    }

    /// <inheritdoc />
    public async Task ConfirmarProcessamentoAsync(
        string receiptHandle,
        CancellationToken ct = default)
    {
        await _sqs.DeleteMessageAsync(_queueUrl, receiptHandle, ct);
    }

    /// <summary>
    /// Cria os atributos da mensagem SQS.
    /// Inclui metadados para filtragem e o TraceParent para tracing distribuído.
    /// </summary>
    private static Dictionary<string, MessageAttributeValue> CriarAtributos(
        MensagemConfirmacao mensagem)
    {
        var attrs = new Dictionary<string, MessageAttributeValue>
        {
            ["Tipo"] = new()
            {
                DataType = "String",
                StringValue = "ConfirmacaoPagamento"
            },
            ["Moeda"] = new()
            {
                DataType = "String",
                StringValue = mensagem.Moeda
            }
        };

        // Propaga o TraceId para tracing distribuído entre produtor e consumidor
        var traceId = mensagem.TraceId ?? Activity.Current?.Id;
        if (!string.IsNullOrEmpty(traceId))
        {
            attrs["TraceParent"] = new()
            {
                DataType = "String",
                StringValue = traceId
            };
        }

        return attrs;
    }
}
