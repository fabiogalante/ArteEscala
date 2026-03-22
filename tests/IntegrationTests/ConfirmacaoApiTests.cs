namespace ArteEscala.IntegrationTests;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArteEscala.Application.DTOs;
using ArteEscala.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

/// <summary>
/// Testes de integração da API de confirmação de pagamentos.
/// 
/// Utiliza WebApplicationFactory para criar uma instância real da API em memória,
/// com banco de dados SQLite in-memory e fila local (Channels).
/// 
/// Esses testes validam o fluxo completo:
/// Request HTTP → Controller → Validação → Publisher → Fila
/// </summary>
public class ConfirmacaoApiTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public ConfirmacaoApiTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                // Substitui o DbContext por um banco SQLite in-memory para testes
                var descriptor = services.SingleOrDefault(
                    d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));

                if (descriptor != null)
                    services.Remove(descriptor);

                services.AddDbContext<AppDbContext>(options =>
                {
                    options.UseSqlite("Data Source=:memory:");
                });

                // Garante que o banco é criado
                var sp = services.BuildServiceProvider();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                db.Database.OpenConnection();
                db.Database.EnsureCreated();
            });
        });

        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task Post_ConfirmacaoValida_DeveRetornar202Accepted()
    {
        // Arrange
        var request = new ConfirmacaoRequest
        {
            PagamentoId = Guid.NewGuid(),
            Valor = 250.00m,
            Moeda = "BRL",
            OrigemPagamento = "PIX"
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/confirmacao", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);

        var body = await response.Content.ReadFromJsonAsync<ConfirmacaoResponse>();
        body.Should().NotBeNull();
        body!.MensagemId.Should().NotBeEmpty();
        body.Status.Should().Be("EmProcessamento");
    }

    [Fact]
    public async Task Post_ConfirmacaoSemPagamentoId_DeveRetornar400()
    {
        // Arrange
        var request = new ConfirmacaoRequest
        {
            PagamentoId = Guid.Empty, // Inválido
            Valor = 100m,
            Moeda = "BRL"
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/confirmacao", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Post_ConfirmacaoComValorNegativo_DeveRetornar400()
    {
        // Arrange
        var request = new ConfirmacaoRequest
        {
            PagamentoId = Guid.NewGuid(),
            Valor = -50m,
            Moeda = "BRL"
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/confirmacao", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Post_ConfirmacaoComMoedaInvalida_DeveRetornar400()
    {
        // Arrange
        var request = new ConfirmacaoRequest
        {
            PagamentoId = Guid.NewGuid(),
            Valor = 100m,
            Moeda = "INVALIDA"
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/confirmacao", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Post_LoteValido_DeveRetornar202ComTodosOsIds()
    {
        // Arrange
        var request = new ConfirmacaoLoteRequest
        {
            Confirmacoes = Enumerable.Range(1, 5).Select(i => new ConfirmacaoRequest
            {
                PagamentoId = Guid.NewGuid(),
                Valor = i * 100m,
                Moeda = "BRL",
                OrigemPagamento = "PIX"
            }).ToList()
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/confirmacao/lote", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);

        var body = await response.Content.ReadFromJsonAsync<ConfirmacaoLoteResponse>(
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        body.Should().NotBeNull();
        body!.TotalRecebidas.Should().Be(5);
        body.Mensagens.Should().HaveCount(5);
    }

    [Fact]
    public async Task Get_ConfirmacaoInexistente_DeveRetornar404()
    {
        // Act
        var response = await _client.GetAsync($"/api/confirmacao/{Guid.NewGuid()}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Get_Ping_DeveRetornar200()
    {
        // Act
        var response = await _client.GetAsync("/api/ping");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Get_HealthCheck_DeveRetornar200()
    {
        // Act
        var response = await _client.GetAsync("/health");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    public void Dispose()
    {
        _client.Dispose();
    }
}

// Necessário para WebApplicationFactory descobrir o ponto de entrada
// quando o Program.cs usa top-level statements
public partial class Program { }
