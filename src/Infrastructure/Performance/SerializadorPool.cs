namespace ArteEscala.Infrastructure.Performance;

using System.Buffers;
using System.Text;
using System.Text.Json;

// ═══════════════════════════════════════════════════════════════════════════
//  Capítulo 1.4 — Técnicas para Reduzir Alocações: Span<T>, Memory<T> e
//  ArrayPool<T>
//
//  O PROBLEMA COM ALOCAÇÕES FREQUENTES:
//  Em um sistema que processa milhares de mensagens por segundo, cada vez que
//  fazemos JsonSerializer.Serialize(obj) o runtime:
//    1. Aloca um novo byte[] no heap
//    2. Escreve o JSON nele
//    3. Converte para string (outra alocação)
//    4. Abandona o byte[] — que vai para o GC coletar
//
//  Com 5.000 msg/s e ~200 bytes por mensagem = ~1 MB de alocações/segundo
//  só na serialização. O GC acorda com frequência, introduzindo latências
//  imprevisíveis (stop-the-world nas coleções Gen0/Gen1).
//
//  A SOLUÇÃO: ArrayPool<T>
//  ArrayPool<T>.Shared é um pool de arrays gerenciado pelo runtime.
//  Em vez de alocar um novo array para cada operação, "alugamos" um do pool,
//  usamos, e devolvemos. O mesmo array é reutilizado por chamadas subsequentes,
//  reduzindo drasticamente a pressão no GC.
//
//  O PAPEL DO Span<T> e Memory<T>:
//  - Span<T>   = janela sobre memória CONTÍGUA qualquer (array, stack, nativo)
//                SEM alocação. Vive apenas na stack (ref struct).
//                Ideal para operações síncronas em hot paths.
//
//  - Memory<T> = similar ao Span<T>, mas pode ser armazenado em campos de
//                classe e atravessar await (diferente do Span<T>).
//                Ideal quando você precisa passar um buffer por código async.
//
//  COMO FUNCIONA O PIPELINE OTIMIZADO:
//
//  [Objeto .NET]
//      │
//      ▼
//  byte[] alugado do ArrayPool (sem alocação nova)
//      │
//      ▼ Utf8JsonWriter escreve direto no buffer (sem string intermediária)
//  Span<byte> com exatamente os bytes escritos
//      │
//      ▼ Encoding.UTF8.GetString(span) = string final
//  string resultado
//      │
//      ▼
//  byte[] devolvido ao pool (reutilizado na próxima chamada)
//
// ═══════════════════════════════════════════════════════════════════════════

/// <summary>
/// Serializador JSON otimizado para alto volume usando ArrayPool e Span/Memory.
///
/// Demonstra os padrões do Capítulo 1.4 do livro:
/// - <see cref="ArrayPool{T}"/>: reutilização de buffers para evitar alocações
/// - <see cref="Span{T}"/>: leitura de memória sem cópia
/// - <see cref="Memory{T}"/>: buffer passável por código async
/// - <see cref="ReadOnlySpan{T}"/>: desserialização sem conversão string→bytes
/// </summary>
public static class SerializadorPool
{
    // Tamanho inicial do buffer alugado.
    // O ArrayPool vai arredondar para a próxima potência de 2 acima deste valor.
    // Para mensagens de ~300 bytes em JSON, 4KB é generoso o suficiente para
    // evitar a necessidade de rearranjamentos (resize).
    private const int TamanhoBufferInicial = 4096;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    /// <summary>
    /// Serializa um objeto para string JSON usando ArrayPool para o buffer
    /// intermediário, evitando uma alocação de byte[] no heap gerenciado.
    ///
    /// Comparação de alocações por chamada:
    /// - Abordagem padrão: 1x byte[] + 1x string → 2 alocações no heap
    /// - Esta abordagem:  0x byte[] (pool) + 1x string → 1 alocação no heap
    ///
    /// Em 10.000 chamadas/segundo, economizamos ~10.000 arrays por segundo
    /// que precisariam ser coletados pelo GC.
    /// </summary>
    public static string Serializar<T>(T objeto)
    {
        // ─── Passo 1: Alugar buffer do pool ───────────────────────────────
        // ArrayPool<byte>.Shared é thread-safe e gerenciado pelo runtime.
        // O buffer retornado pode ser MAIOR que o solicitado (arredondamento
        // para potência de 2). Isso é intencional — o pool mantém tamanhos
        // padronizados para maximizar reutilização.
        var buffer = ArrayPool<byte>.Shared.Rent(TamanhoBufferInicial);

        try
        {
            // ─── Passo 2: Escrever JSON diretamente no buffer alugado ──────
            // MemoryStream sobre o buffer existente — sem nova alocação.
            // Utf8JsonWriter grava UTF-8 diretamente, sem passar por string.
            using var stream = new MemoryStream(buffer);
            using var writer = new Utf8JsonWriter(stream);

            JsonSerializer.Serialize(writer, objeto, JsonOptions);

            // ─── Passo 3: Criar Span<byte> sobre os bytes escritos ────────
            // Span<T> é uma "janela" sobre memória existente.
            // Não copia nada — apenas registra onde começa e quantos bytes há.
            // stream.Position indica exatamente quantos bytes foram escritos.
            var bytesEscritos = (int)stream.Position;
            ReadOnlySpan<byte> span = buffer.AsSpan(0, bytesEscritos);

            // ─── Passo 4: Converter para string (única alocação necessária) ─
            // Encoding.UTF8.GetString(ReadOnlySpan<byte>) é otimizado para
            // receber spans sem alocação de array intermediário.
            return Encoding.UTF8.GetString(span);
        }
        finally
        {
            // ─── Passo 5: Devolver o buffer ao pool ───────────────────────
            // CRÍTICO: sempre devolver no finally para evitar "vazamento" de
            // buffers do pool. Sem o return, o pool acaba tendo que criar
            // novos arrays, perdendo o benefício da reutilização.
            // O parâmetro `clearArray: false` evita zerar o buffer (perf).
            ArrayPool<byte>.Shared.Return(buffer, clearArray: false);
        }
    }

    /// <summary>
    /// Desserializa JSON a partir de uma string usando ReadOnlySpan&lt;byte&gt;,
    /// evitando a conversão interna string→byte[] que JsonSerializer faria.
    ///
    /// O overload JsonSerializer.Deserialize(ReadOnlySpan&lt;byte&gt;) é mais
    /// eficiente porque:
    /// - Recebe diretamente os bytes UTF-8
    /// - Evita a conversão de string para byte[] que o overload de string faz
    /// - Processa com um único pass sobre a memória
    ///
    /// Quando usar: quando o JSON já está em bytes (ex: payload de rede,
    /// resposta HTTP, stream de arquivo). Neste caso convertemos string→span
    /// para demonstrar o padrão, mas o ganho real é em pipelines onde os
    /// bytes chegam prontos (sem passar por string).
    /// </summary>
    public static T? Desserializar<T>(string json)
    {
        // ─── Abordagem com Span<byte> ─────────────────────────────────────
        // Alugamos um buffer para os bytes UTF-8 da string.
        // Isso parece contradizer o objetivo, mas em produção esta função
        // receberia ReadOnlyMemory<byte> diretamente do transport layer,
        // eliminando qualquer alocação.
        var maxBytes = Encoding.UTF8.GetMaxByteCount(json.Length);
        var buffer = ArrayPool<byte>.Shared.Rent(maxBytes);

        try
        {
            // Converte string → bytes no buffer alugado (sem alocação nova)
            var bytesEscritos = Encoding.UTF8.GetBytes(json, buffer);

            // ReadOnlySpan<byte> é uma janela somente-leitura sobre esses bytes.
            // Passamos para o Deserialize sem copiar nada.
            ReadOnlySpan<byte> span = buffer.AsSpan(0, bytesEscritos);

            return JsonSerializer.Deserialize<T>(span, JsonOptions);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: false);
        }
    }

    /// <summary>
    /// Demonstra o uso de Memory&lt;T&gt; (vs Span&lt;T&gt;) para cenários async.
    ///
    /// DIFERENÇA FUNDAMENTAL:
    /// - Span&lt;T&gt;  é um "ref struct" — vive APENAS na stack, não pode cruzar
    ///              um await (a stack muda após o yield do async).
    ///
    /// - Memory&lt;T&gt; pode ser armazenado em campos de classe e passado para
    ///              métodos async, pois é um struct normal que pode ir para o heap.
    ///
    /// Use Span&lt;T&gt; em hot paths síncronos (máximo performance).
    /// Use Memory&lt;T&gt; quando precisar atravessar boundaries async.
    /// </summary>
    public static async Task<T?> DesserializarAsync<T>(
        Memory<byte> buffer,
        int bytesValidos,
        CancellationToken ct = default)
    {
        // Memory<byte>.Span retorna um Span<byte> sobre os mesmos bytes.
        // Este cast é gratuito — sem cópia, sem alocação.
        // Aqui podemos usar Span pois não há await após esta linha.
        var span = buffer.Span[..bytesValidos];

        // Simulamos I/O assíncrono (ex: leitura de stream de rede)
        await Task.Yield();

        // Após o await, NÃO poderíamos usar 'span' se ela fosse local
        // definida antes do await — mas aqui é redeclarada depois do yield.
        // Esta estrutura demonstra por que Memory<T> existe: o 'buffer'
        // (Memory<T>) foi preservado através do await; o 'span' é recriado.
        var spanPosAwait = buffer.Span[..bytesValidos];
        return JsonSerializer.Deserialize<T>(spanPosAwait, JsonOptions);
    }
}
