using ArteEscala.Infrastructure.Extensions;
using ArteEscala.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Serilog;

// ════════════════════════════════════════════════════════════════
//  ArteEscala API — Ponto de entrada
//  
//  Pipeline de inicialização:
//  1. Configura Serilog (antes de tudo, para capturar erros de startup)
//  2. Registra serviços (DI)
//  3. Configura o pipeline HTTP (middlewares)
//  4. Garante que o banco de dados está criado
//  5. Inicia o servidor Kestrel
// ════════════════════════════════════════════════════════════════

// Serilog é configurado cedo para capturar falhas durante a inicialização
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    Log.Information("Iniciando ArteEscala API...");

    var builder = WebApplication.CreateBuilder(args);

    // ─── Serilog ───
    builder.Host.UseSerilog((context, config) =>
        config.ConfigurarSerilog(context.Configuration));

    // ─── Kestrel: limites para alta performance ───
    builder.WebHost.ConfigureKestrel(options =>
    {
        options.Limits.MaxConcurrentConnections = 5000;
        options.Limits.MaxRequestBodySize = 10 * 1024 * 1024; // 10 MB
        options.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(120);
        options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(30);
    });

    // ─── Services ───
    builder.Services.AddControllers();
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new()
        {
            Title = "ArteEscala - Confirmação de Pagamentos API",
            Version = "v1",
            Description = "API de alta performance para processamento de confirmações de pagamento. " +
                          "Parte do projeto prático do eBook 'A Arte da Escala'.",
            Contact = new()
            {
                Name = "Fabio Galante Mans",
                Url = new Uri("https://www.aprendadotnet.com.br")
            }
        });
    });

    // Registro centralizado de dependências
    builder.Services
        .AddApplicationServices()
        .AddDatabase(builder.Configuration)
        .AddMessaging(builder.Configuration)
        .AddResilience()
        .AddObservability("ArteEscala.API");

    // ─── Health Checks ───
    builder.Services.AddHealthChecks()
        .AddDbContextCheck<AppDbContext>("database");

    var app = builder.Build();

    // ─── Middleware Pipeline ───
    // A ordem importa! Middlewares são executados na sequência de registro.

    // Serilog request logging: registra cada requisição com status, duração e path
    app.UseSerilogRequestLogging(options =>
    {
        options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
        {
            diagnosticContext.Set("RequestHost", httpContext.Request.Host.Value);
            diagnosticContext.Set("UserAgent", httpContext.Request.Headers.UserAgent.ToString());
        };
    });

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    // Middleware de correlação: garante que cada request tenha um CorrelationId
    app.Use(async (context, next) =>
    {
        if (!context.Request.Headers.ContainsKey("X-Correlation-Id"))
        {
            context.Request.Headers.Append(
                "X-Correlation-Id", Guid.NewGuid().ToString());
        }

        var correlationId = context.Request.Headers["X-Correlation-Id"].ToString();
        context.Response.Headers.Append("X-Correlation-Id", correlationId);

        // Adiciona ao contexto do Serilog para todos os logs desta request
        using (Serilog.Context.LogContext.PushProperty("CorrelationId", correlationId))
        {
            await next();
        }
    });

    app.UseRouting();
    app.MapControllers();
    app.MapHealthChecks("/health");

    // ─── Garantir banco de dados criado ───
    using (var scope = app.Services.CreateScope())
    {
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.EnsureCreatedAsync();
        Log.Information("Banco de dados verificado/criado com sucesso");
    }

    Log.Information(
        "ArteEscala API iniciada. Swagger disponível em /swagger. " +
        "Health check em /health");

    await app.RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Aplicação encerrada devido a uma exceção fatal");
    throw;
}
finally
{
    Log.CloseAndFlush();
}
