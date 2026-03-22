#!/usr/bin/env dotnet-script
// ════════════════════════════════════════════════════════════════
//  Script de Teste de Carga — ArteEscala
//
//  Simula envio massivo de confirmações para a API.
//  Usa HttpClient com concorrência controlada para gerar carga.
//
//  Uso (requer dotnet-script ou pode ser compilado como Console App):
//    dotnet run --project scripts/LoadTest.csproj
//
//  Ou simplesmente com o .NET CLI (copie para um Console App):
//    dotnet new console -n LoadTest
//    // Cole o conteúdo abaixo em Program.cs
//    dotnet run
//
//  Configuração:
//    TOTAL_REQUESTS  = Total de requisições a enviar
//    CONCURRENCY     = Requisições simultâneas
//    BASE_URL        = Endereço da API
// ════════════════════════════════════════════════════════════════

using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;

// ─── Configuração ───
const int TOTAL_REQUESTS = 1000;
const int CONCURRENCY = 50;
const string BASE_URL = "http://localhost:5000";

Console.WriteLine("════════════════════════════════════════════════════");
Console.WriteLine("  ArteEscala — Teste de Carga");
Console.WriteLine("════════════════════════════════════════════════════");
Console.WriteLine($"  Total de requisições:  {TOTAL_REQUESTS}");
Console.WriteLine($"  Concorrência máxima:   {CONCURRENCY}");
Console.WriteLine($"  URL base:              {BASE_URL}");
Console.WriteLine("════════════════════════════════════════════════════");
Console.WriteLine();

// ─── Verificação de conectividade ───
using var healthClient = new HttpClient { BaseAddress = new Uri(BASE_URL) };
try
{
    var ping = await healthClient.GetAsync("/api/ping");
    ping.EnsureSuccessStatusCode();
    Console.WriteLine("[OK] API acessível. Iniciando teste de carga...\n");
}
catch (Exception ex)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"[ERRO] Não foi possível conectar à API: {ex.Message}");
    Console.WriteLine("Certifique-se de que a API está rodando em " + BASE_URL);
    Console.ResetColor();
    return;
}

// ─── Métricas ───
var stopwatch = Stopwatch.StartNew();
int sucesso = 0;
int falha = 0;
var latencias = new List<long>();
var semaforo = new SemaphoreSlim(CONCURRENCY);
var lockObj = new object();

// ─── Envio Paralelo ───
var moedas = new[] { "BRL", "USD", "EUR" };
var origens = new[] { "PIX", "CartaoCredito", "Boleto", "TED" };
var random = new Random();

var tasks = Enumerable.Range(0, TOTAL_REQUESTS).Select(async i =>
{
    await semaforo.WaitAsync();
    try
    {
        using var client = new HttpClient { BaseAddress = new Uri(BASE_URL) };
        
        var request = new
        {
            PagamentoId = Guid.NewGuid(),
            Valor = Math.Round((decimal)(random.NextDouble() * 9999 + 1), 2),
            Moeda = moedas[random.Next(moedas.Length)],
            OrigemPagamento = origens[random.Next(origens.Length)]
        };

        var sw = Stopwatch.StartNew();
        var response = await client.PostAsJsonAsync("/api/confirmacao", request);
        sw.Stop();

        lock (lockObj)
        {
            latencias.Add(sw.ElapsedMilliseconds);

            if (response.IsSuccessStatusCode)
                Interlocked.Increment(ref sucesso);
            else
                Interlocked.Increment(ref falha);
        }

        // Progresso a cada 100 requisições
        var total = sucesso + falha;
        if (total % 100 == 0)
        {
            Console.Write($"\r  Progresso: {total}/{TOTAL_REQUESTS} " +
                          $"({(double)total / TOTAL_REQUESTS:P0})");
        }
    }
    catch
    {
        Interlocked.Increment(ref falha);
    }
    finally
    {
        semaforo.Release();
    }
});

await Task.WhenAll(tasks);
stopwatch.Stop();

// ─── Relatório ───
Console.WriteLine("\n");
Console.WriteLine("════════════════════════════════════════════════════");
Console.WriteLine("  RESULTADOS DO TESTE DE CARGA");
Console.WriteLine("════════════════════════════════════════════════════");
Console.WriteLine();

Console.ForegroundColor = ConsoleColor.Green;
Console.WriteLine($"  Sucessos:              {sucesso}");
Console.ResetColor();

if (falha > 0)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"  Falhas:                {falha}");
    Console.ResetColor();
}
else
{
    Console.WriteLine($"  Falhas:                {falha}");
}

Console.WriteLine();
Console.WriteLine($"  Tempo total:           {stopwatch.Elapsed.TotalSeconds:F2}s");
Console.WriteLine($"  Throughput:            {TOTAL_REQUESTS / stopwatch.Elapsed.TotalSeconds:F1} req/s");

if (latencias.Count > 0)
{
    latencias.Sort();
    Console.WriteLine();
    Console.WriteLine("  Latência (ms):");
    Console.WriteLine($"    Mínima:              {latencias[0]}ms");
    Console.WriteLine($"    Média:               {latencias.Average():F1}ms");
    Console.WriteLine($"    Mediana (p50):       {latencias[latencias.Count / 2]}ms");
    Console.WriteLine($"    p95:                 {latencias[(int)(latencias.Count * 0.95)]}ms");
    Console.WriteLine($"    p99:                 {latencias[(int)(latencias.Count * 0.99)]}ms");
    Console.WriteLine($"    Máxima:              {latencias[^1]}ms");
}

Console.WriteLine();
Console.WriteLine("════════════════════════════════════════════════════");

// ─── Teste de Lote (Batch) ───
Console.WriteLine("\n  Testando endpoint de lote (100 confirmações)...\n");

using var batchClient = new HttpClient { BaseAddress = new Uri(BASE_URL) };
var loteRequest = new
{
    Confirmacoes = Enumerable.Range(1, 100).Select(_ => new
    {
        PagamentoId = Guid.NewGuid(),
        Valor = Math.Round((decimal)(random.NextDouble() * 999 + 1), 2),
        Moeda = "BRL",
        OrigemPagamento = "PIX"
    }).ToArray()
};

var batchSw = Stopwatch.StartNew();
var batchResponse = await batchClient.PostAsJsonAsync("/api/confirmacao/lote", loteRequest);
batchSw.Stop();

if (batchResponse.IsSuccessStatusCode)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine($"  [OK] Lote de 100 mensagens aceito em {batchSw.ElapsedMilliseconds}ms");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"  [ERRO] Lote rejeitado: {batchResponse.StatusCode}");
    Console.ResetColor();
}

Console.WriteLine("\n  Teste de carga finalizado.\n");
