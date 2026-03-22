namespace ArteEscala.API.Controllers;

using ArteEscala.Application.DTOs;
using ArteEscala.Application.Interfaces;
using ArteEscala.Infrastructure.Observability;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

/// <summary>
/// Controller principal para recebimento de confirmações de pagamento.
/// 
/// Padrão "Aceitar e Processar Depois":
/// - Valida os dados de entrada
/// - Publica a mensagem na fila (SQS ou in-memory)
/// - Retorna HTTP 202 Accepted imediatamente
/// 
/// O processamento real ocorre no Worker (consumidor).
/// O cliente pode consultar o status via GET /api/confirmacao/{mensagemId}.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public sealed class ConfirmacaoController : ControllerBase
{
    private readonly IConfirmacaoPublisher _publisher;
    private readonly IConfirmacaoQueryService _queryService;
    private readonly IValidator<ConfirmacaoRequest> _validator;
    private readonly IValidator<ConfirmacaoLoteRequest> _loteValidator;
    private readonly ConfirmacaoMetrics _metrics;
    private readonly ILogger<ConfirmacaoController> _logger;

    public ConfirmacaoController(
        IConfirmacaoPublisher publisher,
        IConfirmacaoQueryService queryService,
        IValidator<ConfirmacaoRequest> validator,
        IValidator<ConfirmacaoLoteRequest> loteValidator,
        ConfirmacaoMetrics metrics,
        ILogger<ConfirmacaoController> logger)
    {
        _publisher = publisher;
        _queryService = queryService;
        _validator = validator;
        _loteValidator = loteValidator;
        _metrics = metrics;
        _logger = logger;
    }

    /// <summary>
    /// Recebe uma confirmação de pagamento individual.
    /// A mensagem é enfileirada para processamento assíncrono.
    /// </summary>
    /// <param name="request">Dados da confirmação de pagamento</param>
    /// <returns>ID da mensagem para rastreamento</returns>
    /// <response code="202">Mensagem aceita para processamento</response>
    /// <response code="400">Dados inválidos</response>
    [HttpPost]
    [ProducesResponseType(typeof(ConfirmacaoResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Confirmar(
        [FromBody] ConfirmacaoRequest request,
        CancellationToken ct)
    {
        // Validação explícita com FluentValidation
        var validationResult = await _validator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return BadRequest(new
            {
                Erros = validationResult.Errors.Select(e => new
                {
                    Campo = e.PropertyName,
                    Mensagem = e.ErrorMessage
                })
            });
        }

        _metrics.RegistrarRecebida(request.OrigemPagamento);

        var response = await _publisher.PublicarAsync(request, ct);

        _logger.LogInformation(
            "Confirmação aceita: MensagemId={MensagemId}, PagamentoId={PagamentoId}",
            response.MensagemId, request.PagamentoId);

        return Accepted(response);
    }

    /// <summary>
    /// Recebe um lote de confirmações de pagamento (até 100).
    /// Todas as mensagens são enfileiradas com batching otimizado.
    /// </summary>
    /// <param name="request">Lote de confirmações</param>
    /// <returns>IDs das mensagens para rastreamento</returns>
    /// <response code="202">Lote aceito para processamento</response>
    /// <response code="400">Dados inválidos</response>
    [HttpPost("lote")]
    [ProducesResponseType(typeof(ConfirmacaoLoteResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ConfirmarLote(
        [FromBody] ConfirmacaoLoteRequest request,
        CancellationToken ct)
    {
        var validationResult = await _loteValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return BadRequest(new
            {
                Erros = validationResult.Errors.Select(e => new
                {
                    Campo = e.PropertyName,
                    Mensagem = e.ErrorMessage
                })
            });
        }

        _metrics.RegistrarLote(request.Confirmacoes.Count);

        foreach (var item in request.Confirmacoes)
        {
            _metrics.RegistrarRecebida(item.OrigemPagamento);
        }

        var response = await _publisher.PublicarEmLoteAsync(request, ct);

        _logger.LogInformation(
            "Lote aceito: {TotalRecebidas} confirmações enfileiradas",
            response.TotalRecebidas);

        return Accepted(response);
    }

    /// <summary>
    /// Consulta o status de processamento de uma confirmação.
    /// Permite ao cliente verificar se a mensagem foi processada.
    /// </summary>
    /// <param name="mensagemId">ID da mensagem retornado no POST</param>
    /// <returns>Status atual da confirmação</returns>
    /// <response code="200">Status encontrado</response>
    /// <response code="404">Confirmação ainda não processada ou não encontrada</response>
    [HttpGet("{mensagemId:guid}")]
    [ProducesResponseType(typeof(ConfirmacaoStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ObterStatus(
        [FromRoute] Guid mensagemId,
        CancellationToken ct)
    {
        var status = await _queryService.ObterStatusAsync(mensagemId, ct);

        if (status is null)
        {
            return NotFound(new
            {
                Mensagem = "Confirmação ainda não processada ou não encontrada.",
                MensagemId = mensagemId
            });
        }

        return Ok(status);
    }

    /// <summary>
    /// Health check simples para verificar se a API está respondendo.
    /// </summary>
    [HttpGet("/api/ping")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult Ping()
    {
        return Ok(new
        {
            Status = "Healthy",
            Timestamp = DateTime.UtcNow,
            Version = "1.0.0"
        });
    }
}
