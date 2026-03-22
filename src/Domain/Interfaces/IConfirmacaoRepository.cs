namespace ArteEscala.Domain.Interfaces;

using ArteEscala.Domain.Entities;

/// <summary>
/// Contrato para persistência de confirmações.
/// Segue o princípio de inversão de dependência (DIP):
/// o domínio define a interface, a infraestrutura implementa.
/// </summary>
public interface IConfirmacaoRepository
{
    /// <summary>
    /// Verifica se uma mensagem com o ID especificado já foi processada.
    /// Usado para garantia de idempotência.
    /// </summary>
    Task<bool> ExistePorIdMensagemAsync(Guid idMensagem, CancellationToken ct = default);

    /// <summary>
    /// Persiste uma nova confirmação no banco de dados.
    /// </summary>
    Task AdicionarAsync(Confirmacao confirmacao, CancellationToken ct = default);

    /// <summary>
    /// Busca uma confirmação pelo ID.
    /// </summary>
    Task<Confirmacao?> ObterPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Busca uma confirmação pelo ID da mensagem original.
    /// </summary>
    Task<Confirmacao?> ObterPorIdMensagemAsync(Guid idMensagem, CancellationToken ct = default);
}
