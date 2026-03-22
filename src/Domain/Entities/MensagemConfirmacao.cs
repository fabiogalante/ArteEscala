namespace ArteEscala.Domain.Entities;

/// <summary>
/// Envelope de mensagem que trafega pela fila SQS.
/// Contém os dados da confirmação e metadados para rastreabilidade.
/// </summary>
public sealed class MensagemConfirmacao
{
    /// <summary>
    /// Identificador único da mensagem — usado para garantia de idempotência.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Identificador do pagamento sendo confirmado.
    /// </summary>
    public Guid PagamentoId { get; set; }

    /// <summary>
    /// Valor do pagamento confirmado.
    /// </summary>
    public decimal Valor { get; set; }

    /// <summary>
    /// Código ISO da moeda (ex: BRL, USD).
    /// </summary>
    public string Moeda { get; set; } = "BRL";

    /// <summary>
    /// Origem do pagamento (ex: PIX, CartaoCredito, Boleto).
    /// </summary>
    public string? OrigemPagamento { get; set; }

    /// <summary>
    /// Timestamp UTC de quando a mensagem foi criada.
    /// </summary>
    public DateTime CriadoEm { get; set; }

    /// <summary>
    /// TraceId para correlação de tracing distribuído.
    /// Propagado do produtor para o consumidor via atributos SQS.
    /// </summary>
    public string? TraceId { get; set; }
}
