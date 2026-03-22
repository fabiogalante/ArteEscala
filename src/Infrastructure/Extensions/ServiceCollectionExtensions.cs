namespace ArteEscala.Infrastructure.Extensions;

using Amazon.SQS;
using ArteEscala.Application.Handlers;
using ArteEscala.Application.Interfaces;
using ArteEscala.Application.Services;
using ArteEscala.Domain.Interfaces;
using ArteEscala.Infrastructure.Messaging;
using ArteEscala.Infrastructure.Observability;
using ArteEscala.Infrastructure.Persistence;
using ArteEscala.Infrastructure.Resilience;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Polly;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

/// <summary>
/// Métodos de extensão para registro centralizado de dependências.
/// Cada método registra um grupo lógico de serviços, mantendo o Program.cs limpo.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registra todas as dependências da camada de domínio e aplicação.
    /// </summary>
    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services)
    {
        // Application Services
        services.AddScoped<IConfirmacaoPublisher, ConfirmacaoPublisher>();
        services.AddScoped<IConfirmacaoHandler, ConfirmacaoHandler>();
        services.AddScoped<IConfirmacaoQueryService, ConfirmacaoQueryService>();

        // Validators (FluentValidation)
        services.AddValidatorsFromAssemblyContaining<
            Application.Validators.ConfirmacaoRequestValidator>();

        return services;
    }

    /// <summary>
    /// Registra o banco de dados (SQLite para desenvolvimento).
    /// Em produção, substituir por PostgreSQL, SQL Server ou outro SGBD.
    /// </summary>
    public static IServiceCollection AddDatabase(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Data Source=confirmacoes.db";

        services.AddDbContext<AppDbContext>(options =>
        {
            options.UseSqlite(connectionString);
            // Desabilitar tracking global para leituras mais rápidas
            options.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
        });

        services.AddScoped<IConfirmacaoRepository, ConfirmacaoRepository>();

        return services;
    }

    /// <summary>
    /// Registra o provedor de mensageria (SQS ou in-memory).
    /// 
    /// Quando SQS:UseLocalQueue = true, usa uma fila in-memory baseada em Channels.
    /// Caso contrário, configura o cliente AWS SQS com as credenciais padrão.
    /// </summary>
    public static IServiceCollection AddMessaging(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var useLocalQueue = configuration.GetValue<bool>("SQS:UseLocalQueue");

        if (useLocalQueue)
        {
            services.AddSingleton<IFilaMensageria, FilaInMemory>();
        }
        else
        {
            // Configura o AWS SDK usando a cadeia padrão de credenciais:
            // 1. Variáveis de ambiente (AWS_ACCESS_KEY_ID, AWS_SECRET_ACCESS_KEY)
            // 2. Perfil de instância EC2/ECS
            // 3. Arquivo ~/.aws/credentials (perfil "default")
            services.AddDefaultAWSOptions(configuration.GetAWSOptions());
            services.AddAWSService<IAmazonSQS>();
            services.AddSingleton<IFilaMensageria, SqsProdutor>();
        }

        return services;
    }

    /// <summary>
    /// Registra as políticas de resiliência (Polly) como serviço singleton.
    /// </summary>
    public static IServiceCollection AddResilience(
        this IServiceCollection services)
    {
        services.AddSingleton(sp =>
        {
            var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
            return ResilienciaPolicies.CriarPipelinePadrao(loggerFactory);
        });

        return services;
    }

    /// <summary>
    /// Registra métricas e tracing com OpenTelemetry.
    /// </summary>
    public static IServiceCollection AddObservability(
        this IServiceCollection services,
        string serviceName)
    {
        services.AddSingleton<ConfirmacaoMetrics>();

        services.AddOpenTelemetry()
            .WithTracing(tracing =>
            {
                tracing
                    .SetResourceBuilder(
                        ResourceBuilder.CreateDefault()
                            .AddService(serviceName))
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddSource("ArteEscala.Confirmacao")
                    .AddConsoleExporter();
            });

        return services;
    }

    /// <summary>
    /// Configura o Serilog para logs estruturados em JSON.
    /// 
    /// Sinks:
    /// - Console: formato compacto JSON (ideal para containers/CloudWatch)
    /// - Arquivo: logs rotativos em /logs/ (fallback para debug local)
    /// 
    /// Enrichers:
    /// - MachineName: identifica a instância
    /// - EnvironmentName: identifica o ambiente (Development, Production)
    /// - ThreadId: correlação com threads do pool
    /// </summary>
    public static LoggerConfiguration ConfigurarSerilog(
        this LoggerConfiguration config,
        IConfiguration appConfig)
    {
        return config
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
            .MinimumLevel.Override("System", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.WithMachineName()
            .Enrich.WithEnvironmentName()
            .Enrich.WithThreadId()
            .WriteTo.Console(new CompactJsonFormatter())
            .WriteTo.File(
                new CompactJsonFormatter(),
                "logs/arte-escala-.json",
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                fileSizeLimitBytes: 50_000_000);
    }
}
