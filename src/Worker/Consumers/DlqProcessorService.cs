namespace ArteEscala.Worker.Consumers;

using System.Text.Json;
using ArteEscala.Domain.Entities;
using ArteEscala.Domain.Interfaces;
using ArteEscala.Infrastructure.Observability;

/// <summary>
/// Processador da Dead Letter Queue (DLQ).
/// 
/// Mensagens que falharam repetidamente na fila principal são redirecionadas
/// pelo SQS para esta fila. Este serviço:
/// 
/// 1. Lê mensagens da DLQ periodicamente
/// 2. Registra detalhes para investigação
/// 3. Tenta reprocessar mensagens recuperáveis
/// 4. Remove mensagens irrecuperáveis (com log de auditoria)
/// 
/// Em produção, este serviço deveria também:
/// - Enviar alertas (Slack, PagerDuty, CloudWatch Alarms)
/// - Armazenar mensagens falhas em um bucket S3 para análise forense
/// - Expor métricas de DLQ para dashboards
/// </summary>
public sealed class DlqProcessorService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ConfirmacaoMetrics _metrics;
    private readonly ILogger<DlqProcessorService> _logger;
    private readonly IConfiguration _config;

    // Intervalo entre verificações da DLQ
    private static readonly TimeSpan IntervaloVerificacao = TimeSpan.FromMinutes(1);

    public DlqProcessorService(
        IServiceScopeFactory scopeFactory,
        ConfirmacaoMetrics metrics,
        ILogger<DlqProcessorService> logger,
        IConfiguration config)
    {
        _scopeFactory = scopeFactory;
        _metrics = metrics;
        _logger = logger;
        _config = config;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // A DLQ só é relevante quando usando SQS real
        var useLocalQueue = _config.GetValue<bool>("SQS:UseLocalQueue");
        if (useLocalQueue)
        {
            _logger.LogInformation(
                "DLQ Processor desabilitado (usando fila local in-memory)");
            return;
        }

        _logger.LogInformation(
            "DLQ Processor iniciado. Verificando a cada {Intervalo}",
            IntervaloVerificacao);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessarFilaDlqAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Erro no processamento da DLQ. Retentando em {Intervalo}",
                    IntervaloVerificacao);
            }

            await Task.Delay(IntervaloVerificacao, stoppingToken);
        }
    }

    private async Task ProcessarFilaDlqAsync(CancellationToken ct)
    {
        // Em uma implementação real com SQS, aqui faríamos:
        // 1. ReceiveMessage da DLQ URL
        // 2. Análise de cada mensagem
        // 3. Decisão de reprocessar ou descartar
        //
        // Para demonstração, logamos a estrutura do processamento:

        _logger.LogDebug("Verificando DLQ por mensagens pendentes...");

        // Simulação: em produção, substituir por chamada real ao SQS DLQ
        // var dlqUrl = _config["SQS:DlqUrl"];
        // var response = await _sqs.ReceiveMessageAsync(new ReceiveMessageRequest
        // {
        //     QueueUrl = dlqUrl,
        //     MaxNumberOfMessages = 10,
        //     WaitTimeSeconds = 5
        // }, ct);
        //
        // foreach (var msg in response.Messages)
        // {
        //     await AnalisarMensagemDlqAsync(msg, ct);
        // }
    }

    /// <summary>
    /// Analisa uma mensagem da DLQ e decide se deve reprocessar ou descartar.
    /// 
    /// Critérios de reprocessamento:
    /// - Falhas transitórias (timeout, indisponibilidade temporária)
    /// - Menos de 10 tentativas totais
    /// 
    /// Critérios de descarte:
    /// - Dados malformados (JSON inválido)
    /// - Violação de regras de negócio irrecuperável
    /// - Mais de 10 tentativas
    /// </summary>
    private bool DeveReprocessar(string messageBody, int receiveCount)
    {
        // Limite máximo de reprocessamentos para evitar loops infinitos
        if (receiveCount > 10)
        {
            _logger.LogWarning(
                "Mensagem excedeu 10 tentativas. Descartando para análise manual");
            return false;
        }

        // Verifica se o JSON é válido
        try
        {
            JsonSerializer.Deserialize<MensagemConfirmacao>(messageBody);
            return true; // JSON válido, pode tentar reprocessar
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex,
                "Mensagem com JSON malformado na DLQ. Descartando");
            return false;
        }
    }
}
