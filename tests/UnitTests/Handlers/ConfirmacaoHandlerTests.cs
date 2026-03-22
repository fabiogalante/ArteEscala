namespace ArteEscala.UnitTests.Handlers;

using ArteEscala.Application.Handlers;
using ArteEscala.Domain.Entities;
using ArteEscala.Domain.Interfaces;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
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
    private readonly Mock<IConfirmacaoRepository> _repositoryMock;
    private readonly Mock<ILogger<ConfirmacaoHandler>> _loggerMock;
    private readonly ConfirmacaoHandler _handler;

    public ConfirmacaoHandlerTests()
    {
        _repositoryMock = new Mock<IConfirmacaoRepository>();
        _loggerMock = new Mock<ILogger<ConfirmacaoHandler>>();
        _handler = new ConfirmacaoHandler(_repositoryMock.Object, _loggerMock.Object);
    }

    [Fact]
    public async Task ProcessarAsync_MensagemNova_DeveProcessarComSucesso()
    {
        // Arrange
        var mensagem = CriarMensagemValida();

        _repositoryMock
            .Setup(r => r.ExistePorIdMensagemAsync(mensagem.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _repositoryMock
            .Setup(r => r.AdicionarAsync(It.IsAny<Confirmacao>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        await _handler.ProcessarAsync(mensagem);

        // Assert
        _repositoryMock.Verify(
            r => r.AdicionarAsync(
                It.Is<Confirmacao>(c =>
                    c.PagamentoId == mensagem.PagamentoId &&
                    c.Valor == mensagem.Valor &&
                    c.Moeda == mensagem.Moeda &&
                    c.Status == StatusConfirmacao.Processada),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ProcessarAsync_MensagemDuplicada_DeveIgnorar()
    {
        // Arrange
        var mensagem = CriarMensagemValida();

        _repositoryMock
            .Setup(r => r.ExistePorIdMensagemAsync(mensagem.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true); // Já processada!

        // Act
        await _handler.ProcessarAsync(mensagem);

        // Assert — o repositório NÃO deve ser chamado para adicionar
        _repositoryMock.Verify(
            r => r.AdicionarAsync(It.IsAny<Confirmacao>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ProcessarAsync_MensagemNova_DeveUsarIdMensagemParaIdempotencia()
    {
        // Arrange
        var mensagemId = Guid.NewGuid();
        var mensagem = CriarMensagemValida(mensagemId);

        _repositoryMock
            .Setup(r => r.ExistePorIdMensagemAsync(mensagemId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _repositoryMock
            .Setup(r => r.AdicionarAsync(It.IsAny<Confirmacao>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        await _handler.ProcessarAsync(mensagem);

        // Assert — verifica que a busca de idempotência usou o Id da mensagem
        _repositoryMock.Verify(
            r => r.ExistePorIdMensagemAsync(mensagemId, It.IsAny<CancellationToken>()),
            Times.Once);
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
