namespace ArteEscala.Application.Services;

using ArteEscala.Application.DTOs;
using ArteEscala.Application.Interfaces;
using ArteEscala.Domain.Interfaces;

/// <summary>
/// Serviço de consulta de status de confirmações.
/// Permite ao cliente verificar se a confirmação foi processada.
/// </summary>
public sealed class ConfirmacaoQueryService : IConfirmacaoQueryService
{
    private readonly IConfirmacaoRepository _repository;

    public ConfirmacaoQueryService(IConfirmacaoRepository repository)
    {
        _repository = repository;
    }

    public async Task<ConfirmacaoStatusResponse?> ObterStatusAsync(
        Guid mensagemId,
        CancellationToken ct = default)
    {
        var confirmacao = await _repository.ObterPorIdMensagemAsync(mensagemId, ct);

        if (confirmacao is null)
            return null;

        return new ConfirmacaoStatusResponse
        {
            Id = confirmacao.Id,
            MensagemId = mensagemId,
            PagamentoId = confirmacao.PagamentoId,
            Valor = confirmacao.Valor,
            Status = confirmacao.Status.ToString(),
            CriadoEm = confirmacao.CriadoEm,
            ProcessadoEm = confirmacao.ProcessadoEm,
            MotivoFalha = confirmacao.MotivoFalha
        };
    }
}
