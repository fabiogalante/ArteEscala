namespace ArteEscala.Domain.Entities;

/// <summary>
/// Status do ciclo de vida de uma confirmação de pagamento.
/// </summary>
public enum StatusConfirmacao
{
    /// <summary>Mensagem recebida, aguardando processamento.</summary>
    Pendente = 0,

    /// <summary>Processamento concluído com sucesso.</summary>
    Processada = 1,

    /// <summary>Processamento falhou após todas as tentativas.</summary>
    Falha = 2
}
