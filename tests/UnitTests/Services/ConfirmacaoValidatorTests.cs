namespace ArteEscala.UnitTests.Services;

using ArteEscala.Application.DTOs;
using ArteEscala.Application.Validators;
using FluentAssertions;
using Xunit;

/// <summary>
/// Testes do ConfirmacaoRequestValidator — garantia de validação de entrada.
/// </summary>
public class ConfirmacaoRequestValidatorTests
{
    private readonly ConfirmacaoRequestValidator _validator = new();

    [Fact]
    public async Task Validate_RequestValido_DevePassar()
    {
        var request = new ConfirmacaoRequest
        {
            PagamentoId = Guid.NewGuid(),
            Valor = 150.00m,
            Moeda = "BRL",
            OrigemPagamento = "PIX"
        };

        var result = await _validator.ValidateAsync(request);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Validate_PagamentoIdVazio_DeveFalhar()
    {
        var request = new ConfirmacaoRequest
        {
            PagamentoId = Guid.Empty,
            Valor = 100m,
            Moeda = "BRL"
        };

        var result = await _validator.ValidateAsync(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "PagamentoId");
    }

    [Fact]
    public async Task Validate_ValorZero_DeveFalhar()
    {
        var request = new ConfirmacaoRequest
        {
            PagamentoId = Guid.NewGuid(),
            Valor = 0m,
            Moeda = "BRL"
        };

        var result = await _validator.ValidateAsync(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Valor");
    }

    [Fact]
    public async Task Validate_ValorAcimaDoLimite_DeveFalhar()
    {
        var request = new ConfirmacaoRequest
        {
            PagamentoId = Guid.NewGuid(),
            Valor = 2_000_000m,
            Moeda = "BRL"
        };

        var result = await _validator.ValidateAsync(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Valor");
    }

    [Fact]
    public async Task Validate_MoedaInvalida_DeveFalhar()
    {
        var request = new ConfirmacaoRequest
        {
            PagamentoId = Guid.NewGuid(),
            Valor = 100m,
            Moeda = "XYZ"
        };

        var result = await _validator.ValidateAsync(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Moeda");
    }

    [Theory]
    [InlineData("BRL")]
    [InlineData("USD")]
    [InlineData("EUR")]
    public async Task Validate_MoedasAceitas_DevePassar(string moeda)
    {
        var request = new ConfirmacaoRequest
        {
            PagamentoId = Guid.NewGuid(),
            Valor = 100m,
            Moeda = moeda
        };

        var result = await _validator.ValidateAsync(request);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Validate_OrigemInvalida_DeveFalhar()
    {
        var request = new ConfirmacaoRequest
        {
            PagamentoId = Guid.NewGuid(),
            Valor = 100m,
            Moeda = "BRL",
            OrigemPagamento = "Bitcoin"
        };

        var result = await _validator.ValidateAsync(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "OrigemPagamento");
    }

    [Fact]
    public async Task Validate_OrigemNula_DevePassar()
    {
        var request = new ConfirmacaoRequest
        {
            PagamentoId = Guid.NewGuid(),
            Valor = 100m,
            Moeda = "BRL",
            OrigemPagamento = null
        };

        var result = await _validator.ValidateAsync(request);

        result.IsValid.Should().BeTrue();
    }
}
