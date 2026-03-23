namespace ArteEscala.UnitTests.Handlers;

using ArteEscala.Application.Handlers;
using ArteEscala.Domain.Entities;
using ArteEscala.Domain.Interfaces;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

/// <summary>
/// Testes do ConfirmacaoHandler — a peça central do processamento.
///
/// Cenários cobertos:
/// - Processamento normal de uma mensagem nova
/// - Idempotência: rejeição de mensagens duplicadas
/// - Valores de domínio corretos após processamento
/// </summary>
public class ConfirmacaoHandlerTests
{
    private readonly IConfirmacaoRepository _repository;
    private readonly ILogger<ConfirmacaoHandler> _logger;
    private readonly ConfirmacaoHandler _handler;

    public ConfirmacaoHandlerTests()
    {
        _repository = Substitute.For<IConfirmacaoRepository>();
        _logger = Substitute.For<ILogger<ConfirmacaoHandler>>();
        _handler = new ConfirmacaoHandler(_repository, _logger);
    }

    [Fact]
    public async Task ProcessarAsync_MensagemNova_DeveProcessarComSucesso()
    {
        // Arrange
        var mensagem = CriarMensagemValida();

        _repository.ExistePorIdMensagemAsync(mensagem.Id, Arg.Any<CancellationToken>())
            .Returns(false);

        _repository.AdicionarAsync(Arg.Any<Confirmacao>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        // Act
        await _handler.ProcessarAsync(mensagem);

        // Assert
        await _repository.Received(1).AdicionarAsync(
            Arg.Is<Confirmacao>(c =>
                c.PagamentoId == mensagem.PagamentoId &&
                c.Valor == mensagem.Valor &&
                c.Moeda == mensagem.Moeda &&
                c.Status == StatusConfirmacao.Processada),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessarAsync_MensagemDuplicada_DeveIgnorar()
    {
        // Arrange
        var mensagem = CriarMensagemValida();

        _repository.ExistePorIdMensagemAsync(mensagem.Id, Arg.Any<CancellationToken>())
            .Returns(true); // Já processada!

        // Act
        await _handler.ProcessarAsync(mensagem);

        // Assert — o repositório NÃO deve ser chamado para adicionar
        await _repository.DidNotReceive().AdicionarAsync(
            Arg.Any<Confirmacao>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessarAsync_MensagemNova_DeveUsarIdMensagemParaIdempotencia()
    {
        // Arrange
        var mensagemId = Guid.NewGuid();
        var mensagem = CriarMensagemValida(mensagemId);

        _repository.ExistePorIdMensagemAsync(mensagemId, Arg.Any<CancellationToken>())
            .Returns(false);

        _repository.AdicionarAsync(Arg.Any<Confirmacao>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        // Act
        await _handler.ProcessarAsync(mensagem);

        // Assert — verifica que a busca de idempotência usou o Id da mensagem
        await _repository.Received(1).ExistePorIdMensagemAsync(
            mensagemId, Arg.Any<CancellationToken>());
    }

    private static MensagemConfirmacao CriarMensagemValida(Guid? id = null)
    {
        return new MensagemConfirmacao
        {
            Id = id ?? Guid.NewGuid(),
            PagamentoId = Guid.NewGuid(),
            Valor = 150.00m,
            Moeda = "BRL",
            OrigemPagamento = "PIX",
            CriadoEm = DateTime.UtcNow
        };
    }
}
