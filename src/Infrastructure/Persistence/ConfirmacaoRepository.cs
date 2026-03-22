namespace ArteEscala.Infrastructure.Persistence;

using ArteEscala.Domain.Entities;
using ArteEscala.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// Implementação do repositório de confirmações usando Entity Framework Core.
/// Encapsula as queries e operações de banco de dados.
/// </summary>
public sealed class ConfirmacaoRepository : IConfirmacaoRepository
{
    private readonly AppDbContext _context;

    public ConfirmacaoRepository(AppDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task<bool> ExistePorIdMensagemAsync(
        Guid idMensagem, CancellationToken ct = default)
    {
        // AnyAsync é mais eficiente que FirstOrDefaultAsync para verificação de existência.
        // O banco para a busca no primeiro registro encontrado.
        return await _context.Confirmacoes
            .AsNoTracking()
            .AnyAsync(c => c.IdMensagem == idMensagem, ct);
    }

    /// <inheritdoc />
    public async Task AdicionarAsync(
        Confirmacao confirmacao, CancellationToken ct = default)
    {
        _context.Confirmacoes.Add(confirmacao);
        await _context.SaveChangesAsync(ct);
    }

    /// <inheritdoc />
    public async Task<Confirmacao?> ObterPorIdAsync(
        Guid id, CancellationToken ct = default)
    {
        return await _context.Confirmacoes
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, ct);
    }

    /// <inheritdoc />
    public async Task<Confirmacao?> ObterPorIdMensagemAsync(
        Guid idMensagem, CancellationToken ct = default)
    {
        return await _context.Confirmacoes
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.IdMensagem == idMensagem, ct);
    }
}
