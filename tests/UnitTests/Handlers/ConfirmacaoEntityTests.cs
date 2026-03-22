namespace ArteEscala.UnitTests.Handlers;

using ArteEscala.Domain.Entities;
using FluentAssertions;
using Xunit;

/// <summary>
/// Testes da entidade Confirmacao — validação das regras de domínio.
/// </summary>
public class ConfirmacaoEntityTests
{
    [Fact]
    public void CriarDeNovaMensagem_DadosValidos_DeveCriarComStatusPendente()
    {
        // Act
        var confirmacao = Confirmacao.CriarDeNovaMensagem(
            idMensagem: Guid.NewGuid(),
            pagamentoId: Guid.NewGuid(),
            valor: 100.50m,
            moeda: "BRL",
            origemPagamento: "PIX");

        // Assert
        confirmacao.Id.Should().NotBeEmpty();
        confirmacao.Status.Should().Be(StatusConfirmacao.Pendente);
        confirmacao.Valor.Should().Be(100.50m);
        confirmacao.Moeda.Should().Be("BRL");
        confirmacao.TentativasProcessamento.Should().Be(0);
        confirmacao.ProcessadoEm.Should().BeNull();
    }

    [Fact]
    public void CriarDeNovaMensagem_ValorZero_DeveLancarExcecao()
    {
        // Act & Assert
        var act = () => Confirmacao.CriarDeNovaMensagem(
            idMensagem: Guid.NewGuid(),
            pagamentoId: Guid.NewGuid(),
            valor: 0,
            moeda: "BRL",
            origemPagamento: null);

        act.Should().Throw<ArgumentException>()
            .WithMessage("*valor*positivo*");
    }

    [Fact]
    public void CriarDeNovaMensagem_ValorNegativo_DeveLancarExcecao()
    {
        // Act & Assert
        var act = () => Confirmacao.CriarDeNovaMensagem(
            idMensagem: Guid.NewGuid(),
            pagamentoId: Guid.NewGuid(),
            valor: -50m,
            moeda: "BRL",
            origemPagamento: null);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void MarcarComoProcessada_DeveAtualizarStatusETimestamp()
    {
        // Arrange
        var confirmacao = Confirmacao.CriarDeNovaMensagem(
            Guid.NewGuid(), Guid.NewGuid(), 100m, "BRL", null);

        // Act
        confirmacao.MarcarComoProcessada();

        // Assert
        confirmacao.Status.Should().Be(StatusConfirmacao.Processada);
        confirmacao.ProcessadoEm.Should().NotBeNull();
        confirmacao.ProcessadoEm.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
        confirmacao.TentativasProcessamento.Should().Be(1);
    }

    [Fact]
    public void MarcarComoFalha_DeveRegistrarMotivoEIncrementarTentativas()
    {
        // Arrange
        var confirmacao = Confirmacao.CriarDeNovaMensagem(
            Guid.NewGuid(), Guid.NewGuid(), 100m, "BRL", null);

        // Act
        confirmacao.MarcarComoFalha("Timeout na API do gateway");

        // Assert
        confirmacao.Status.Should().Be(StatusConfirmacao.Falha);
        confirmacao.MotivoFalha.Should().Be("Timeout na API do gateway");
        confirmacao.TentativasProcessamento.Should().Be(1);
    }
}
