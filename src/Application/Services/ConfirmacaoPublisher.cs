namespace ArteEscala.Application.Services;

using System.Diagnostics;
using ArteEscala.Application.DTOs;
using ArteEscala.Application.Interfaces;
using ArteEscala.Domain.Entities;
using ArteEscala.Domain.Interfaces;
using Microsoft.Extensions.Logging;

/// <summary>
/// Serviço produtor: recebe requisições da API, cria as mensagens
/// e as publica na fila de mensageria.
/// 
/// Responsabilidades:
/// - Criar o envelope da mensagem com ID único
/// - Propagar o TraceId para tracing distribuído
/// - Delegar o envio ao IFilaMensageria (SQS, RabbitMQ, etc.)
/// </summary>
public sealed class ConfirmacaoPublisher : IConfirmacaoPublisher
{
    private readonly IFilaMensageria _fila;
    private readonly ILogger<ConfirmacaoPublisher> _logger;

    public ConfirmacaoPublisher(
        IFilaMensageria fila,
        ILogger<ConfirmacaoPublisher> logger)
    {
        _fila = fila;
        _logger = logger;
    }

    public async Task<ConfirmacaoResponse> PublicarAsync(
        ConfirmacaoRequest request,
        CancellationToken ct = default)
    {
        var mensagem = CriarMensagem(request);

        _logger.LogInformation(
            "Publicando confirmação {MensagemId} para pagamento {PagamentoId}, valor {Valor} {Moeda}",
            mensagem.Id, mensagem.PagamentoId, mensagem.Valor, mensagem.Moeda);

        await _fila.EnviarAsync(mensagem, ct);

        _logger.LogInformation(
            "Confirmação {MensagemId} publicada com sucesso",
            mensagem.Id);

        return new ConfirmacaoResponse
        {
            MensagemId = mensagem.Id,
            Status = "EmProcessamento",
            RecebidoEm = mensagem.CriadoEm
        };
    }

    public async Task<ConfirmacaoLoteResponse> PublicarEmLoteAsync(
        ConfirmacaoLoteRequest request,
        CancellationToken ct = default)
    {
        var mensagens = request.Confirmacoes
            .Select(CriarMensagem)
            .ToList();

        _logger.LogInformation(
            "Publicando lote de {Quantidade} confirmações",
            mensagens.Count);

        await _fila.EnviarEmLoteAsync(mensagens, ct);

        _logger.LogInformation(
            "Lote de {Quantidade} confirmações publicado com sucesso",
            mensagens.Count);

        return new ConfirmacaoLoteResponse
        {
            TotalRecebidas = mensagens.Count,
            Mensagens = mensagens.Select(m => new ConfirmacaoResponse
            {
                MensagemId = m.Id,
                Status = "EmProcessamento",
                RecebidoEm = m.CriadoEm
            }).ToList()
        };
    }

    /// <summary>
    /// Cria o envelope de mensagem a partir do request da API.
    /// Gera um ID único (usado para idempotência) e propaga o TraceId corrente.
    /// </summary>
    private static MensagemConfirmacao CriarMensagem(ConfirmacaoRequest request)
    {
        return new MensagemConfirmacao
        {
            Id = Guid.NewGuid(),
            PagamentoId = request.PagamentoId,
            Valor = request.Valor,
            Moeda = request.Moeda,
            OrigemPagamento = request.OrigemPagamento,
            CriadoEm = DateTime.UtcNow,
            TraceId = Activity.Current?.Id
        };
    }
}
