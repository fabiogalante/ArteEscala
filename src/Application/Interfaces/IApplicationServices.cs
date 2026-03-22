namespace ArteEscala.Application.Interfaces;

using ArteEscala.Application.DTOs;

/// <summary>
/// Serviço de aplicação para publicação de confirmações na fila.
/// Orquestra validação, criação da mensagem e envio à mensageria.
/// </summary>
public interface IConfirmacaoPublisher
{
    Task<ConfirmacaoResponse> PublicarAsync(ConfirmacaoRequest request, CancellationToken ct = default);
    Task<ConfirmacaoLoteResponse> PublicarEmLoteAsync(ConfirmacaoLoteRequest request, CancellationToken ct = default);
}

/// <summary>
/// Handler responsável pelo processamento de uma mensagem de confirmação.
/// Implementa a lógica de negócio e a garantia de idempotência.
/// </summary>
public interface IConfirmacaoHandler
{
    Task ProcessarAsync(Domain.Entities.MensagemConfirmacao mensagem, CancellationToken ct = default);
}

/// <summary>
/// Serviço para consulta de status de confirmações já processadas.
/// </summary>
public interface IConfirmacaoQueryService
{
    Task<ConfirmacaoStatusResponse?> ObterStatusAsync(Guid mensagemId, CancellationToken ct = default);
}
