namespace ArteEscala.Infrastructure.Resilience;

using Microsoft.Extensions.Logging;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;

/// <summary>
/// Fábrica centralizada de políticas de resiliência usando Polly v8.
/// 
/// Implementa:
/// - Retry com exponential backoff e jitter
/// - Circuit Breaker para proteção contra falhas em cascata
/// - Pipeline combinado (retry + circuit breaker)
/// 
/// O jitter é fundamental para evitar o "thundering herd":
/// quando múltiplos consumidores falham ao mesmo tempo e fazem retry
/// no mesmo instante, sobrecarregando o serviço de destino.
/// </summary>
public static class ResilienciaPolicies
{
    /// <summary>
    /// Cria um pipeline de resiliência combinando retry + circuit breaker.
    /// Ideal para chamadas a serviços externos (HTTP, banco, etc).
    /// </summary>
    public static ResiliencePipeline CriarPipelinePadrao(ILoggerFactory loggerFactory)
    {
        var logger = loggerFactory.CreateLogger("ResilienciaPipeline");

        return new ResiliencePipelineBuilder()
            // ─── Retry com Exponential Backoff ───
            // Tentativas: 3 (total de 4 execuções contando a original)
            // Delays: ~500ms, ~1s, ~2s (com jitter aleatório)
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 3,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = TimeSpan.FromMilliseconds(500),
                OnRetry = args =>
                {
                    logger.LogWarning(
                        "Retry #{AttemptNumber} após {Delay}ms. " +
                        "Exceção: {ExceptionMessage}",
                        args.AttemptNumber,
                        args.RetryDelay.TotalMilliseconds,
                        args.Outcome.Exception?.Message ?? "N/A");
                    return ValueTask.CompletedTask;
                }
            })
            // ─── Circuit Breaker ───
            // Abre após 50% de falhas em 30 segundos (mínimo 10 tentativas)
            // Permanece aberto por 15 segundos antes de testar novamente
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                SamplingDuration = TimeSpan.FromSeconds(30),
                FailureRatio = 0.5,
                MinimumThroughput = 10,
                BreakDuration = TimeSpan.FromSeconds(15),
                OnOpened = args =>
                {
                    logger.LogError(
                        "Circuit Breaker ABERTO. Todas as chamadas serão rejeitadas " +
                        "pelos próximos {BreakDuration}s. Causa: {ExceptionMessage}",
                        args.BreakDuration.TotalSeconds,
                        args.Outcome.Exception?.Message ?? "Falhas acumuladas");
                    return ValueTask.CompletedTask;
                },
                OnClosed = _ =>
                {
                    logger.LogInformation(
                        "Circuit Breaker FECHADO. Operação normal retomada");
                    return ValueTask.CompletedTask;
                },
                OnHalfOpened = _ =>
                {
                    logger.LogWarning(
                        "Circuit Breaker MEIO-ABERTO. Testando uma chamada...");
                    return ValueTask.CompletedTask;
                }
            })
            .Build();
    }

    /// <summary>
    /// Cria um pipeline simples apenas com retry (sem circuit breaker).
    /// Útil para operações internas que não devem ser interrompidas.
    /// </summary>
    public static ResiliencePipeline CriarRetrySimples(
        int maxTentativas = 3,
        int delayBaseMs = 200)
    {
        return new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = maxTentativas,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = TimeSpan.FromMilliseconds(delayBaseMs),
                ShouldHandle = new PredicateBuilder()
                    .Handle<TimeoutException>()
                    .Handle<HttpRequestException>()
                    .Handle<InvalidOperationException>()
            })
            .Build();
    }
}
