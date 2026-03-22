using ArteEscala.Infrastructure.Extensions;
using ArteEscala.Infrastructure.Persistence;
using ArteEscala.Worker.Consumers;
using Microsoft.EntityFrameworkCore;
using Serilog;

// ════════════════════════════════════════════════════════════════
//  ArteEscala Worker — Consumidor de Mensagens
//  
//  Serviço em segundo plano que:
//  1. Consome mensagens da fila (SQS ou in-memory)
//  2. Processa confirmações com controle de concorrência
//  3. Confirma/rejeita mensagens baseado no resultado
//  4. Monitora a DLQ para mensagens problemáticas
// ════════════════════════════════════════════════════════════════

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    Log.Information("Iniciando ArteEscala Worker...");

    var builder = Host.CreateDefaultBuilder(args);

    builder.UseSerilog((context, config) =>
        config.ConfigurarSerilog(context.Configuration));

    builder.ConfigureServices((context, services) =>
    {
        var configuration = context.Configuration;

        // Registro centralizado de dependências (mesmo da API)
        services
            .AddApplicationServices()
            .AddDatabase(configuration)
            .AddMessaging(configuration)
            .AddResilience()
            .AddObservability("ArteEscala.Worker");

        // ─── Consumers (BackgroundServices) ───
        services.AddHostedService<SqsConsumerService>();
        services.AddHostedService<DlqProcessorService>();
    });

    var host = builder.Build();

    // Garantir banco de dados criado
    using (var scope = host.Services.CreateScope())
    {
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.EnsureCreatedAsync();
        Log.Information("Banco de dados verificado/criado com sucesso");
    }

    Log.Information("ArteEscala Worker iniciado. Consumindo mensagens...");

    await host.RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Worker encerrado devido a uma exceção fatal");
    throw;
}
finally
{
    Log.CloseAndFlush();
}
