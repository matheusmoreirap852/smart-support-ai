using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using SmartSupport.AI;
using SmartSupport.Api.Auth;
using SmartSupport.Api.Endpoints;
using SmartSupport.Api.GraphQL;
using SmartSupport.Api.Observability;
using SmartSupport.Api.OpenApi;
using SmartSupport.Application;
using SmartSupport.Infrastructure;
using SmartSupport.Infrastructure.Messaging;
using SmartSupport.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddAi(builder.Configuration)
    .AddSupportAuthentication(builder.Configuration, builder.Environment)
    .AddSupportObservability(builder.Configuration, "smartsupport-api")
    .AddProblemDetails()
    .AddSupportOpenApi();

// Com o broker em memória (demo local), a própria API hospeda o consumidor de triagem.
// Com Kafka/RabbitMQ, o consumo fica no SmartSupport.Worker, que escala de forma independente.
if (string.Equals(builder.Configuration["Messaging:Provider"] ?? "InMemory", "InMemory", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddTicketTriageConsumer();

builder.Services
    .AddGraphQLServer()
    .AddAuthorization()
    .AddQueryType<Query>()
    .AddMutationType<Mutation>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    // Demo: cria o schema na subida. Em produção: migrations aplicadas no pipeline (job de pré-deploy).
    await scope.ServiceProvider.GetRequiredService<SupportDbContext>().Database.EnsureCreatedAsync();
}

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

app.MapOpenApi();
app.MapScalarApiReference(o => o
    .WithTitle("SmartSupport AI API")
    .AddPreferredSecuritySchemes(OpenApiSetup.BearerScheme)
    .EnablePersistentAuthentication());
// Swagger UI sobre o mesmo documento OpenAPI nativo (/openapi/v1.json): botão "Authorize" com Bearer JWT.
app.UseSwaggerUI(o =>
{
    o.SwaggerEndpoint("/openapi/v1.json", "SmartSupport AI API v1");
    o.RoutePrefix = "swagger";
    o.DocumentTitle = "SmartSupport AI - Swagger";
    o.EnablePersistAuthorization();
    o.DisplayRequestDuration();
    o.EnableTryItOutByDefault();
});
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

app.MapTicketEndpoints();
app.MapAssistantEndpoints();
app.MapDevTokenEndpoint();
app.MapGraphQL("/graphql");
app.MapSupportHealthChecks();

app.Run();

public partial class Program;
