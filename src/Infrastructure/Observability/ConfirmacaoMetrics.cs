namespace ArteEscala.Infrastructure.Observability;

using System.Diagnostics;
using System.Diagnostics.Metrics;

// ═══════════════════════════════════════════════════════════════════════════
//  Capítulo 6.4 — Métricas Essenciais
//
//  TIPOS DE INSTRUMENTOS DO SYSTEM.DIAGNOSTICS.METRICS:
//
//  Counter<T>          Valor acumulativo que só cresce.
//                      Ex: total de mensagens processadas desde o início.
//                      Visualização típica: "rate" (taxa por segundo no Grafana).
//
//  Histogram<T>        Distribui valores em buckets para análise estatística.
//                      Ex: duração das operações. Permite calcular p50, p95, p99.
//                      Essencial para SLOs de latência.
//
//  ObservableGauge<T>  Valor instantâneo lido via callback periódico (pull).
//                      O SDK chama o callback a cada intervalo de coleta.
//                      Ideal para valores que já existem no sistema: tamanho
//                      de fila, uso de memória, número de conexões ativas.
//
//  UpDownCounter<T>    Como Counter, mas pode decrementar.
//                      Ex: número de requisições em voo (in-flight requests).
//
//  QUEUE DEPTH — POR QUE É UMA MÉTRICA CRÍTICA:
//  Queue Depth crescendo continuamente indica que o consumidor não consegue
//  acompanhar o ritmo do produtor. É o sinal mais precoce de degradação antes
//  que latências e erros comecem a aparecer para os usuários.
//
//  ALERTAS RECOMENDADOS:
//  - Aviso:   queue_depth > 1.000 por mais de 5 minutos
//  - Crítico: queue_depth > 10.000 por mais de 1 minuto
//
// ═══════════════════════════════════════════════════════════════════════════

/// <summary>
/// Métricas centralizadas do sistema de confirmação.
///
/// Utiliza System.Diagnostics.Metrics (nativo do .NET) para
/// expor contadores e histogramas compatíveis com OpenTelemetry.
///
/// Métricas expostas:
/// - confirmacoes.recebidas: total de mensagens recebidas pela API
/// - confirmacoes.processadas: total processadas com sucesso pelo consumidor
/// - confirmacoes.falhas: total de falhas no processamento
/// - confirmacoes.duplicadas: total de mensagens ignoradas por idempotência
/// - confirmacoes.duracao_processamento: histograma de latência (ms)
/// - confirmacoes.lote_tamanho: histograma do tamanho dos lotes enviados
/// - confirmacoes.fila_profundidade: gauge da profundidade atual da fila
/// </summary>
public sealed class ConfirmacaoMetrics : IDisposable
{
    // ActivitySource para tracing distribuído customizado
    public static readonly ActivitySource ActivitySource = new("ArteEscala.Confirmacao", "1.0.0");

    private readonly Meter _meter;
    private readonly Counter<long> _recebidas;
    private readonly Counter<long> _processadas;
    private readonly Counter<long> _falhas;
    private readonly Counter<long> _duplicadas;
    private readonly Histogram<double> _duracaoProcessamento;
    private readonly Histogram<int> _loteTamanho;

    /// <summary>
    /// Inicializa as métricas.
    /// </summary>
    /// <param name="meterFactory">Factory injetada pelo .NET (preferível ao <c>new Meter()</c>).</param>
    /// <param name="profundidadeFilaProvider">
    /// Callback opcional que retorna a profundidade atual da fila.
    /// Quando fornecido, registra um <c>ObservableGauge</c> que o SDK consulta periodicamente.
    /// </param>
    public ConfirmacaoMetrics(
        IMeterFactory? meterFactory = null,
        Func<int>? profundidadeFilaProvider = null)
    {
        _meter = meterFactory?.Create("ArteEscala.Confirmacao")
            ?? new Meter("ArteEscala.Confirmacao", "1.0.0");

        _recebidas = _meter.CreateCounter<long>(
            "confirmacoes.recebidas",
            unit: "mensagens",
            description: "Total de confirmações recebidas pela API");

        _processadas = _meter.CreateCounter<long>(
            "confirmacoes.processadas",
            unit: "mensagens",
            description: "Total de confirmações processadas com sucesso");

        _falhas = _meter.CreateCounter<long>(
            "confirmacoes.falhas",
            unit: "mensagens",
            description: "Total de falhas no processamento de confirmações");

        _duplicadas = _meter.CreateCounter<long>(
            "confirmacoes.duplicadas",
            unit: "mensagens",
            description: "Total de mensagens duplicadas ignoradas");

        _duracaoProcessamento = _meter.CreateHistogram<double>(
            "confirmacoes.duracao_processamento",
            unit: "ms",
            description: "Duração do processamento de cada confirmação");

        _loteTamanho = _meter.CreateHistogram<int>(
            "confirmacoes.lote_tamanho",
            unit: "mensagens",
            description: "Tamanho dos lotes de mensagens enviados");

        // ─── Capítulo 6.4 — ObservableGauge para Queue Depth ─────────────────
        // CreateObservableGauge registra um callback que o SDK chama periodicamente
        // (controlado pelo intervalo de coleta do OpenTelemetry, padrão: 10s).
        //
        // DIFERENÇA FUNDAMENTAL vs Counter:
        //   Counter:        confirmacoes_processadas_total += 1  (push, acumulativo)
        //   ObservableGauge: () => _channel.Reader.Count          (pull, instantâneo)
        //
        // O callback deve ser:
        // - Rápido (não pode bloquear a thread de coleta)
        // - Thread-safe
        // - Retornar apenas o valor atual, não um delta
        //
        // Quando profundidadeFilaProvider == null (ex: testes unitários ou quando
        // a implementação não suporta leitura síncrona como SQS), o gauge não é
        // registrado para evitar emitir valores -1 que poluiriam os dashboards.
        if (profundidadeFilaProvider is not null)
        {
            _meter.CreateObservableGauge<int>(
                "confirmacoes.fila_profundidade",
                observeValue: profundidadeFilaProvider,
                unit: "mensagens",
                description: "Profundidade atual da fila (número de mensagens aguardando processamento)");
        }
    }

    public void RegistrarRecebida(string? origem = null)
    {
        var tags = origem is not null
            ? new TagList { { "origem", origem } }
            : default;
        _recebidas.Add(1, tags);
    }

    public void RegistrarProcessada(double duracaoMs, string? moeda = null)
    {
        var tags = moeda is not null
            ? new TagList { { "moeda", moeda } }
            : default;
        _processadas.Add(1, tags);
        _duracaoProcessamento.Record(duracaoMs, tags);
    }

    public void RegistrarFalha(string? motivo = null)
    {
        var tags = motivo is not null
            ? new TagList { { "motivo", motivo } }
            : default;
        _falhas.Add(1, tags);
    }

    public void RegistrarDuplicada()
    {
        _duplicadas.Add(1);
    }

    public void RegistrarLote(int tamanho)
    {
        _loteTamanho.Record(tamanho);
    }

    public void Dispose()
    {
        _meter.Dispose();
        ActivitySource.Dispose();
    }
}
