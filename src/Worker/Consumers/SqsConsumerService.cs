namespace ArteEscala.Worker.Consumers;

using System.Diagnostics;
using ArteEscala.Application.Interfaces;
using ArteEscala.Domain.Interfaces;
using ArteEscala.Infrastructure.Observability;
using Polly;

/// <summary>
/// Consumidor principal de mensagens da fila SQS.
/// 
/// Implementa o padrão BackgroundService do .NET para execução contínua.
/// 
/// Ciclo de vida:
/// 1. Recebe mensagens com long polling (até 20s de espera)
/// 2. Processa em paralelo com controle de concorrência (SemaphoreSlim)
/// 3. Confirma (deleta) mensagens processadas com sucesso
/// 4. Mensagens que falham permanecem na fila (visibilityTimeout)
///    e eventualmente vão para a DLQ após N tentativas
/// 
/// O SemaphoreSlim garante que no máximo N mensagens sejam processadas
/// simultaneamente, evitando sobrecarga de recursos (DB, memória, CPU).
/// </summary>
public sealed class SqsConsumerService : BackgroundService
{
    private readonly IFilaMensageria _fila;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ResiliencePipeline _resiliencia;
    private readonly ConfirmacaoMetrics _metrics;
    private readonly ILogger<SqsConsumerService> _logger;
    private readonly IConfiguration _config;
    private readonly SemaphoreSlim _semaforo;

    public SqsConsumerService(
        IFilaMensageria fila,
        IServiceScopeFactory scopeFactory,
        ResiliencePipeline resiliencia,
        ConfirmacaoMetrics metrics,
        ILogger<SqsConsumerService> logger,
        IConfiguration config)
    {
        _fila = fila;
        _scopeFactory = scopeFactory;
        _resiliencia = resiliencia;
        _metrics = metrics;
        _logger = logger;
        _config = config;

        // Concorrência máxima configurável via appsettings
        var maxConcurrency = _config.GetValue<int>("SQS:MaxConcurrency", 20);
        _semaforo = new SemaphoreSlim(maxConcurrency, maxConcurrency);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Consumidor SQS iniciado. Concorrência máxima: {MaxConcurrency}",
            _config.GetValue<int>("SQS:MaxConcurrency", 20));

        // Loop principal: roda continuamente até o cancelamento
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var maxMessages = _config.GetValue<int>("SQS:MaxNumberOfMessages", 10);
                var waitTime = _config.GetValue<int>("SQS:WaitTimeSeconds", 20);

                // Long polling: a chamada bloqueia por até waitTime segundos
                // aguardando mensagens. Muito mais eficiente que short polling.
                var mensagensRecebidas = await _fila.ReceberAsync(
                    maxMensagens: maxMessages,
                    waitTimeSeconds: waitTime,
                    ct: stoppingToken);

                if (mensagensRecebidas.Count == 0)
                {
                    _logger.LogDebug("Nenhuma mensagem recebida neste ciclo");
                    continue;
                }

                _logger.LogInformation(
                    "Recebidas {Quantidade} mensagens. Iniciando processamento paralelo",
                    mensagensRecebidas.Count);

                // Processa todas as mensagens em paralelo,
                // respeitando o limite do semáforo
                var tasks = mensagensRecebidas.Select(mr =>
                    ProcessarComControleAsync(mr, stoppingToken));

                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Encerramento gracioso — esperado ao parar o serviço
                _logger.LogInformation("Consumidor SQS encerrando por solicitação");
            }
            catch (Exception ex)
            {
                // Erro inesperado no loop principal (ex: falha de rede com SQS).
                // Loga e aguarda antes de tentar novamente.
                _logger.LogError(ex,
                    "Erro inesperado no loop do consumidor. Aguardando 5s antes de retomar");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }

        _logger.LogInformation("Consumidor SQS finalizado");
    }

    /// <summary>
    /// Processa uma mensagem individual com:
    /// - Controle de concorrência (SemaphoreSlim)
    /// - Pipeline de resiliência (retry + circuit breaker)
    /// - Tracing distribuído (restaura o TraceId do produtor)
    /// - Métricas de performance
    /// </summary>
    private async Task ProcessarComControleAsync(
        MensagemRecebida mensagemRecebida,
        CancellationToken ct)
    {
        // Aguarda um slot no semáforo (backpressure)
        await _semaforo.WaitAsync(ct);

        var stopwatch = Stopwatch.StartNew();

        try
        {
            var mensagem = mensagemRecebida.Mensagem;

            // ─── Restaurar Tracing Distribuído ───
            // O produtor incluiu o TraceId como atributo da mensagem.
            // Restauramos o contexto aqui para manter a correlação ponta-a-ponta.
            using var activity = ConfirmacaoMetrics.ActivitySource.StartActivity(
                "ProcessarConfirmacao",
                ActivityKind.Consumer,
                parentId: mensagem.TraceId);

            activity?.SetTag("mensagem.id", mensagem.Id.ToString());
            activity?.SetTag("pagamento.id", mensagem.PagamentoId.ToString());
            activity?.SetTag("pagamento.moeda", mensagem.Moeda);
            activity?.SetTag("mensagem.receiveCount", mensagemRecebida.ApproximateReceiveCount);

            _logger.LogDebug(
                "Processando mensagem {MensagemId} (tentativa #{ReceiveCount})",
                mensagem.Id, mensagemRecebida.ApproximateReceiveCount);

            // ─── Execução com Resiliência ───
            // O pipeline do Polly aplica retry com backoff exponencial
            // e circuit breaker automaticamente.
            await _resiliencia.ExecuteAsync(async token =>
            {
                using var scope = _scopeFactory.CreateScope();
                var handler = scope.ServiceProvider
                    .GetRequiredService<IConfirmacaoHandler>();

                await handler.ProcessarAsync(mensagem, token);
            }, ct);

            // ─── Confirmar Processamento (Delete da Fila) ───
            // Só confirmamos APÓS o processamento completo.
            // Se falhar antes, a mensagem volta para a fila após o visibilityTimeout.
            await _fila.ConfirmarProcessamentoAsync(
                mensagemRecebida.ReceiptHandle, ct);

            stopwatch.Stop();
            _metrics.RegistrarProcessada(stopwatch.ElapsedMilliseconds, mensagem.Moeda);

            activity?.SetStatus(ActivityStatusCode.Ok);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            _metrics.RegistrarFalha(ex.GetType().Name);

            _logger.LogError(ex,
                "Falha definitiva ao processar mensagem {MensagemId} após {ElapsedMs}ms. " +
                "A mensagem permanecerá na fila e será retentada ou enviada à DLQ",
                mensagemRecebida.Mensagem.Id,
                stopwatch.ElapsedMilliseconds);

            // NÃO confirmamos (deletamos) a mensagem.
            // Ela permanecerá na fila e será retentada quando o visibilityTimeout expirar.
            // Após maxReceiveCount tentativas, o SQS a moverá para a DLQ.
        }
        finally
        {
            _semaforo.Release();
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Solicitação de encerramento recebida. " +
            "Aguardando conclusão das mensagens em processamento...");

        await base.StopAsync(cancellationToken);

        _logger.LogInformation("Consumidor SQS encerrado com sucesso");
    }
}
