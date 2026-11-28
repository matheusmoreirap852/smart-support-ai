using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Yarp.ReverseProxy.Transforms;

// API Gateway (YARP): ponto único de entrada. Concentra roteamento, rate limiting,
// correlation-id e, em produção, TLS e autenticação na borda, mantendo os serviços internos simples.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddTransforms(ctx => ctx.AddRequestTransform(t =>
    {
        if (!t.ProxyRequest.Headers.Contains("X-Correlation-Id"))
            t.ProxyRequest.Headers.Add("X-Correlation-Id", t.HttpContext.TraceIdentifier);
        return ValueTask.CompletedTask;
    }));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("per-client", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "anon",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 100, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseRateLimiter();
app.MapHealthChecks("/health/live");
app.MapReverseProxy();

app.Run();
