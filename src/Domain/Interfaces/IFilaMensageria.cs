namespace ArteEscala.Domain.Interfaces;

using ArteEscala.Domain.Entities;

/// <summary>
/// Abstração para o sistema de mensageria.
/// Permite trocar a implementação (SQS, RabbitMQ, in-memory)
/// sem alterar o código de aplicação.
/// </summary>
public interface IFilaMensageria
{
    /// <summary>
    /// Envia uma única mensagem para a fila.
    /// </summary>
    Task EnviarAsync(MensagemConfirmacao mensagem, CancellationToken ct = default);

    /// <summary>
    /// Envia um lote de mensagens para a fila.
    /// Implementações devem respeitar os limites do provedor (ex: 10 mensagens por batch no SQS).
    /// </summary>
    Task EnviarEmLoteAsync(IReadOnlyList<MensagemConfirmacao> mensagens, CancellationToken ct = default);

    /// <summary>
    /// Recebe mensagens da fila com long polling.
    /// Retorna as mensagens recebidas e seus handles para posterior confirmação.
    /// </summary>
    Task<IReadOnlyList<MensagemRecebida>> ReceberAsync(
        int maxMensagens = 10,
        int waitTimeSeconds = 20,
        CancellationToken ct = default);

    /// <summary>
    /// Confirma o processamento de uma mensagem (delete da fila).
    /// </summary>
    Task ConfirmarProcessamentoAsync(string receiptHandle, CancellationToken ct = default);
}

/// <summary>
/// Wrapper que combina a mensagem deserializada com o handle do SQS.
/// Necessário para confirmar (deletar) a mensagem após processamento.
/// </summary>
public sealed class MensagemRecebida
{
    public required MensagemConfirmacao Mensagem { get; init; }
    public required string ReceiptHandle { get; init; }
    public required string MessageId { get; init; }
    public int ApproximateReceiveCount { get; init; }
}
