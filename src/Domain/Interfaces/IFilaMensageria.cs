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

    // ─── Capítulo 6.4 — Métricas Essenciais: Queue Depth ────────────────────
    //
    //  Queue Depth (profundidade da fila) é uma das métricas mais importantes
    //  em sistemas de mensageria. Indica quantas mensagens estão aguardando
    //  processamento e serve como sinal precoce de problemas:
    //
    //  - Queue Depth crescendo continuamente → consumidor não acompanha o produtor
    //  - Queue Depth próximo à capacidade máxima → risco de perda de mensagens
    //  - Queue Depth sempre 0 → sistema saudável ou fila ociosa
    //
    //  Tipo de instrumento: ObservableGauge (Gauge Observável)
    //  Diferente de Counter (acumulativo), o Gauge representa um valor instantâneo:
    //  "quantas mensagens há AGORA", não "quantas mensagens passaram pelo sistema".
    //
    //  ObservableGauge vs Gauge:
    //  - ObservableGauge: o SDK faz "pull" — chama um callback periódicamente
    //                     (ex: a cada 10s) para obter o valor atual.
    //                     Ideal para valores que já existem no sistema (ex: Count de um Channel).
    //  - Gauge manual:    o código faz "push" — chama Record() quando o valor muda.
    //                     Ideal para valores calculados em momentos específicos.
    //
    //  Para fila in-memory: Channel.Reader.Count é O(1) e disponível sincronamente.
    //  Para SQS: requer chamada async à AWS (GetQueueAttributesAsync), então
    //  retornamos -1 para indicar "não disponível de forma síncrona".
    //
    /// <summary>
    /// Retorna a profundidade atual da fila (número de mensagens pendentes).
    /// Implementações que não podem consultar o tamanho de forma síncrona devem retornar -1.
    /// </summary>
    int TamanhoApproximado { get; }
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
