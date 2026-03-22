namespace ArteEscala.Domain.Entities;

/// <summary>
/// Entidade principal que representa uma confirmação de pagamento processada.
/// Imutável após criação — segue o princípio de entidades ricas do DDD.
/// </summary>
public sealed class Confirmacao
{
    public Guid Id { get; private set; }
    public Guid IdMensagem { get; private set; }
    public Guid PagamentoId { get; private set; }
    public decimal Valor { get; private set; }
    public string Moeda { get; private set; } = "BRL";
    public string? OrigemPagamento { get; private set; }
    public StatusConfirmacao Status { get; private set; }
    public DateTime CriadoEm { get; private set; }
    public DateTime? ProcessadoEm { get; private set; }
    public string? MotivoFalha { get; private set; }
    public int TentativasProcessamento { get; private set; }

    // EF Core precisa de construtor sem parâmetros
    private Confirmacao() { }

    /// <summary>
    /// Factory method para criar uma nova confirmação a partir de uma mensagem recebida.
    /// </summary>
    public static Confirmacao CriarDeNovaMensagem(
        Guid idMensagem,
        Guid pagamentoId,
        decimal valor,
        string moeda,
        string? origemPagamento)
    {
        if (valor <= 0)
            throw new ArgumentException("O valor deve ser positivo.", nameof(valor));

        return new Confirmacao
        {
            Id = Guid.NewGuid(),
            IdMensagem = idMensagem,
            PagamentoId = pagamentoId,
            Valor = valor,
            Moeda = moeda,
            OrigemPagamento = origemPagamento,
            Status = StatusConfirmacao.Pendente,
            CriadoEm = DateTime.UtcNow,
            TentativasProcessamento = 0
        };
    }

    /// <summary>
    /// Marca a confirmação como processada com sucesso.
    /// </summary>
    public void MarcarComoProcessada()
    {
        Status = StatusConfirmacao.Processada;
        ProcessadoEm = DateTime.UtcNow;
        TentativasProcessamento++;
    }

    /// <summary>
    /// Marca a confirmação como falha, registrando o motivo.
    /// </summary>
    public void MarcarComoFalha(string motivo)
    {
        Status = StatusConfirmacao.Falha;
        MotivoFalha = motivo;
        TentativasProcessamento++;
    }
}
