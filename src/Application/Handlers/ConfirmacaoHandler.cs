namespace ArteEscala.Application.Handlers;

using System.Diagnostics;
using ArteEscala.Application.Interfaces;
using ArteEscala.Domain.Entities;
using ArteEscala.Domain.Interfaces;
using Microsoft.Extensions.Logging;

/// <summary>
/// Handler responsável pelo processamento de mensagens de confirmação.
/// 
/// Implementa:
/// - Verificação de idempotência (rejeita mensagens já processadas)
/// - Criação da entidade de domínio
/// - Persistência no banco de dados
/// - Logging estruturado com métricas de performance
/// 
/// Este handler é instanciado em escopo (Scoped) pelo consumidor,
/// garantindo que cada mensagem tenha seu próprio DbContext.
/// </summary>
public sealed class ConfirmacaoHandler : IConfirmacaoHandler
{
    private readonly IConfirmacaoRepository _repository;
    private readonly ILogger<ConfirmacaoHandler> _logger;

    public ConfirmacaoHandler(
        IConfirmacaoRepository repository,
        ILogger<ConfirmacaoHandler> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public async Task ProcessarAsync(
        MensagemConfirmacao mensagem,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();

        // ─── 1. Verificação de Idempotência ───
        // Consulta o repositório para verificar se esta mensagem já foi processada.
        // Crucial para garantia at-least-once: mensagens duplicadas são ignoradas.
        bool jaProcessada = await _repository.ExistePorIdMensagemAsync(mensagem.Id, ct);

        if (jaProcessada)
        {
            _logger.LogWarning(
                "Mensagem {MensagemId} já processada. Ignorando duplicata. PagamentoId={PagamentoId}",
                mensagem.Id, mensagem.PagamentoId);
            return;
        }

        // ─── 2. Criação da Entidade de Domínio ───
        // O factory method encapsula as regras de criação e validação.
        var confirmacao = Confirmacao.CriarDeNovaMensagem(
            idMensagem: mensagem.Id,
            pagamentoId: mensagem.PagamentoId,
            valor: mensagem.Valor,
            moeda: mensagem.Moeda,
            origemPagamento: mensagem.OrigemPagamento);

        try
        {
            // ─── 3. Simulação de Processamento de Negócio ───
            // Em um sistema real, aqui ocorreria:
            // - Validação com serviços externos (antifraude, compliance)
            // - Atualização do status do pagamento no sistema de origem
            // - Emissão de eventos de domínio (PagamentoConfirmado)
            await SimularProcessamentoNegocioAsync(mensagem, ct);

            // ─── 4. Persistência ───
            confirmacao.MarcarComoProcessada();
            await _repository.AdicionarAsync(confirmacao, ct);

            stopwatch.Stop();

            _logger.LogInformation(
                "Confirmação {MensagemId} processada com sucesso em {ElapsedMs}ms. " +
                "PagamentoId={PagamentoId}, Valor={Valor} {Moeda}",
                mensagem.Id,
                stopwatch.ElapsedMilliseconds,
                mensagem.PagamentoId,
                mensagem.Valor,
                mensagem.Moeda);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();

            confirmacao.MarcarComoFalha(ex.Message);

            _logger.LogError(ex,
                "Falha ao processar confirmação {MensagemId} após {ElapsedMs}ms. " +
                "PagamentoId={PagamentoId}, Erro={Erro}",
                mensagem.Id,
                stopwatch.ElapsedMilliseconds,
                mensagem.PagamentoId,
                ex.Message);

            // Re-lança a exceção para que o consumidor não confirme (delete) a mensagem.
            // A mensagem permanecerá na fila e será retentada ou enviada à DLQ.
            throw;
        }
    }

    /// <summary>
    /// Simula o processamento de regras de negócio.
    /// Em produção, substituir por chamadas reais a serviços externos.
    /// </summary>
    private static async Task SimularProcessamentoNegocioAsync(
        MensagemConfirmacao mensagem,
        CancellationToken ct)
    {
        // Simula latência de processamento (10-50ms)
        var delay = Random.Shared.Next(10, 50);
        await Task.Delay(delay, ct);

        // Simula falha em 1% das mensagens para demonstrar resiliência
        if (Random.Shared.NextDouble() < 0.01)
        {
            throw new InvalidOperationException(
                $"Falha simulada no processamento do pagamento {mensagem.PagamentoId}");
        }
    }
}
