namespace ArteEscala.Application.Validators;

using ArteEscala.Application.DTOs;
using FluentValidation;

/// <summary>
/// Validação das requisições de confirmação de pagamento.
/// Executada antes do enfileiramento para rejeitar dados inválidos o mais cedo possível.
/// </summary>
public sealed class ConfirmacaoRequestValidator : AbstractValidator<ConfirmacaoRequest>
{
    // Moedas ISO 4217 aceitas pelo sistema
    private static readonly HashSet<string> MoedasValidas = new(StringComparer.OrdinalIgnoreCase)
    {
        "BRL", "USD", "EUR", "GBP", "JPY", "ARS", "CLP", "COP", "MXN", "PEN"
    };

    private static readonly HashSet<string> OrigensValidas = new(StringComparer.OrdinalIgnoreCase)
    {
        "PIX", "CartaoCredito", "CartaoDebito", "Boleto", "TED", "TransferenciaBancaria"
    };

    public ConfirmacaoRequestValidator()
    {
        RuleFor(x => x.PagamentoId)
            .NotEmpty()
            .WithMessage("O ID do pagamento é obrigatório.");

        RuleFor(x => x.Valor)
            .GreaterThan(0)
            .WithMessage("O valor deve ser maior que zero.")
            .LessThanOrEqualTo(1_000_000m)
            .WithMessage("O valor máximo por confirmação é R$ 1.000.000,00.");

        RuleFor(x => x.Moeda)
            .NotEmpty()
            .WithMessage("A moeda é obrigatória.")
            .Must(m => MoedasValidas.Contains(m))
            .WithMessage("Moeda inválida. Valores aceitos: BRL, USD, EUR, GBP, JPY, ARS, CLP, COP, MXN, PEN.");

        RuleFor(x => x.OrigemPagamento)
            .Must(o => o is null || OrigensValidas.Contains(o))
            .WithMessage("Origem de pagamento inválida. Valores aceitos: PIX, CartaoCredito, CartaoDebito, Boleto, TED, TransferenciaBancaria.");
    }
}

/// <summary>
/// Validação do lote de confirmações.
/// </summary>
public sealed class ConfirmacaoLoteRequestValidator : AbstractValidator<ConfirmacaoLoteRequest>
{
    public ConfirmacaoLoteRequestValidator()
    {
        RuleFor(x => x.Confirmacoes)
            .NotEmpty()
            .WithMessage("O lote deve conter ao menos uma confirmação.")
            .Must(c => c.Count <= 100)
            .WithMessage("O lote não pode exceder 100 confirmações.");

        RuleForEach(x => x.Confirmacoes)
            .SetValidator(new ConfirmacaoRequestValidator());
    }
}
