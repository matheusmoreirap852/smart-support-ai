using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using SmartSupport.AI;
using SmartSupport.Application;
using SmartSupport.Infrastructure;
using SmartSupport.Infrastructure.Messaging;

// Worker: processo independente que escala horizontalmente conforme o lag do tópico
// (no Kubernetes, via KEDA). Compartilha os casos de uso com a API (mesmo núcleo, outro adaptador de entrada).
var builder = Host.CreateApplicationBuilder(args);

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddAi(builder.Configuration)
    .AddTicketTriageConsumer();

var otlp = builder.Configuration["Otel:Endpoint"];
builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("smartsupport-worker"))
    .WithTracing(t =>
    {
        t.AddSource("SmartSupport.Messaging", "Microsoft.SemanticKernel*");
        if (!string.IsNullOrWhiteSpace(otlp)) t.AddOtlpExporter(o => o.Endpoint = new Uri(otlp));
    });

builder.Build().Run();
