namespace ArteEscala.Application.DTOs;

/// <summary>
/// DTO de entrada para requisições de confirmação de pagamento.
/// Validado via FluentValidation antes do enfileiramento.
/// </summary>
public sealed record ConfirmacaoRequest
{
    /// <summary>Identificador do pagamento a confirmar.</summary>
    public Guid PagamentoId { get; init; }

    /// <summary>Valor do pagamento.</summary>
    public decimal Valor { get; init; }

    /// <summary>Código ISO da moeda (ex: BRL, USD). Padrão: BRL.</summary>
    public string Moeda { get; init; } = "BRL";

    /// <summary>Origem do pagamento (ex: PIX, CartaoCredito, Boleto).</summary>
    public string? OrigemPagamento { get; init; }
}

/// <summary>
/// DTO de resposta retornado imediatamente ao cliente (HTTP 202 Accepted).
/// Contém o ID da mensagem para rastreamento posterior.
/// </summary>
public sealed record ConfirmacaoResponse
{
    public Guid MensagemId { get; init; }
    public string Status { get; init; } = "EmProcessamento";
    public DateTime RecebidoEm { get; init; }
}

/// <summary>
/// DTO de resposta para consultas de status de uma confirmação.
/// </summary>
public sealed record ConfirmacaoStatusResponse
{
    public Guid Id { get; init; }
    public Guid MensagemId { get; init; }
    public Guid PagamentoId { get; init; }
    public decimal Valor { get; init; }
    public string Status { get; init; } = default!;
    public DateTime CriadoEm { get; init; }
    public DateTime? ProcessadoEm { get; init; }
    public string? MotivoFalha { get; init; }
}

/// <summary>
/// DTO para envio em lote de confirmações.
/// </summary>
public sealed record ConfirmacaoLoteRequest
{
    public IReadOnlyList<ConfirmacaoRequest> Confirmacoes { get; init; } = Array.Empty<ConfirmacaoRequest>();
}

/// <summary>
/// DTO de resposta do envio em lote.
/// </summary>
public sealed record ConfirmacaoLoteResponse
{
    public int TotalRecebidas { get; init; }
    public IReadOnlyList<ConfirmacaoResponse> Mensagens { get; init; } = Array.Empty<ConfirmacaoResponse>();
}
