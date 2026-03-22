namespace ArteEscala.Infrastructure.Persistence;

using ArteEscala.Domain.Entities;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// DbContext para persistência das confirmações de pagamento.
/// Utiliza SQLite para simplificar execução local.
/// Em produção, substituir por PostgreSQL ou SQL Server.
/// </summary>
public sealed class AppDbContext : DbContext
{
    public DbSet<Confirmacao> Confirmacoes => Set<Confirmacao>();

    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Confirmacao>(entity =>
        {
            entity.ToTable("Confirmacoes");

            entity.HasKey(e => e.Id);

            // Índice único no IdMensagem para garantia de idempotência.
            // Tentativas de inserção com IdMensagem duplicado falharão
            // no banco, servindo como segunda camada de proteção.
            entity.HasIndex(e => e.IdMensagem)
                .IsUnique()
                .HasDatabaseName("IX_Confirmacoes_IdMensagem");

            entity.HasIndex(e => e.PagamentoId)
                .HasDatabaseName("IX_Confirmacoes_PagamentoId");

            entity.HasIndex(e => e.Status)
                .HasDatabaseName("IX_Confirmacoes_Status");

            entity.Property(e => e.Valor)
                .HasPrecision(18, 2);

            entity.Property(e => e.Moeda)
                .HasMaxLength(3);

            entity.Property(e => e.OrigemPagamento)
                .HasMaxLength(50);

            entity.Property(e => e.MotivoFalha)
                .HasMaxLength(500);

            entity.Property(e => e.Status)
                .HasConversion<string>()
                .HasMaxLength(20);
        });
    }
}
