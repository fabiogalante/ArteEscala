namespace ArteEscala.Infrastructure.Observability;

using System.Diagnostics;
using System.Diagnostics.Metrics;

/// <summary>
/// Métricas centralizadas do sistema de confirmação.
/// 
/// Utiliza System.Diagnostics.Metrics (nativo do .NET 8) para
/// expor contadores e histogramas compatíveis com OpenTelemetry.
/// 
/// Métricas expostas:
/// - confirmacoes.recebidas: total de mensagens recebidas pela API
/// - confirmacoes.processadas: total processadas com sucesso pelo consumidor
/// - confirmacoes.falhas: total de falhas no processamento
/// - confirmacoes.duplicadas: total de mensagens ignoradas por idempotência
/// - confirmacoes.duracao_processamento: histograma de latência (ms)
/// - confirmacoes.lote_tamanho: histograma do tamanho dos lotes enviados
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

    public ConfirmacaoMetrics(IMeterFactory? meterFactory = null)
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
