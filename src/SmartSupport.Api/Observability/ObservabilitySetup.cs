using System.Diagnostics.Metrics;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace SmartSupport.Api.Observability;

/// <summary>
/// Observabilidade com OpenTelemetry (traces, métricas e logs correlacionados).
/// O exportador OTLP envia para o Datadog Agent (APM) ou para qualquer backend compatível
/// (Jaeger, Grafana Tempo), sem acoplar o código a um fornecedor.
/// </summary>
public static class ObservabilitySetup
{
    public const string MeterName = "SmartSupport.Api";

    public static IServiceCollection AddSupportObservability(this IServiceCollection services, IConfiguration config, string serviceName)
    {
        var otlp = config["Otel:Endpoint"]; // ex.: http://datadog-agent:4317

        services.AddOpenTelemetry()
            .ConfigureResource(r => r
                .AddService(serviceName, serviceVersion: config["Otel:ServiceVersion"] ?? "1.0.0")
                .AddAttributes([new("deployment.environment", config["Otel:Environment"] ?? "local")]))
            .WithTracing(t =>
            {
                t.AddAspNetCoreInstrumentation(o => o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health"))
                 .AddHttpClientInstrumentation()
                 .AddEntityFrameworkCoreInstrumentation()
                 .AddSource("SmartSupport.Messaging", "Microsoft.SemanticKernel*");
                if (!string.IsNullOrWhiteSpace(otlp)) t.AddOtlpExporter(o => o.Endpoint = new Uri(otlp));
            })
            .WithMetrics(m =>
            {
                m.AddAspNetCoreInstrumentation()
                 .AddHttpClientInstrumentation()
                 .AddRuntimeInstrumentation()
                 .AddMeter(MeterName, "Microsoft.SemanticKernel*");
                if (!string.IsNullOrWhiteSpace(otlp)) m.AddOtlpExporter(o => o.Endpoint = new Uri(otlp));
            });

        services.AddSingleton<SupportMetrics>();

        var health = services.AddHealthChecks();
        if (config.GetConnectionString("Postgres") is { Length: > 0 } pg)
            health.AddNpgSql(pg, tags: ["ready"]);
        if (config.GetConnectionString("Redis") is { Length: > 0 } redis)
            health.AddRedis(redis, tags: ["ready"]);

        return services;
    }

    /// <summary>Liveness não depende de nada externo; readiness verifica dependências (usado pelo Kubernetes).</summary>
    public static void MapSupportHealthChecks(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new() { Predicate = c => c.Tags.Contains("ready") });
    }
}

/// <summary>Métricas de negócio (aparecem no Datadog como métricas customizadas).</summary>
public sealed class SupportMetrics
{
    private readonly Counter<long> _ticketsCreated;
    private readonly Counter<long> _assistantQuestions;

    public SupportMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(ObservabilitySetup.MeterName);
        _ticketsCreated = meter.CreateCounter<long>("smartsupport.tickets.created", description: "Tickets abertos");
        _assistantQuestions = meter.CreateCounter<long>("smartsupport.assistant.questions", description: "Perguntas ao assistente");
    }

    public void TicketCreated() => _ticketsCreated.Add(1);
    public void AssistantQuestion() => _assistantQuestions.Add(1);
}
