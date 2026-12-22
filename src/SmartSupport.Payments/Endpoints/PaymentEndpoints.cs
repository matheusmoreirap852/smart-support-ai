using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using SmartSupport.Payments.Configuration;
using SmartSupport.Payments.Domain;
using SmartSupport.Payments.Persistence;
using SmartSupport.Payments.Services;

namespace SmartSupport.Payments.Endpoints;

public static class PaymentEndpoints
{
    public const string CheckoutRateLimit = "checkout";

    /// <summary>
    /// No Container App, o proxy acrescenta o IP real no fim do X-Forwarded-For; os valores anteriores vêm do cliente
    /// e podem ser forjados.
    /// </summary>
    public static string ClientIp(HttpContext http) =>
        http.Request.Headers["X-Forwarded-For"].ToString()
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault()
        ?? http.Connection.RemoteIpAddress?.ToString()
        ?? "desconhecido";

    public static void MapPaymentEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/catalog", (ServiceCatalog catalog, IOptions<PaymentOptions> options) =>
                Results.Ok(catalog.List().Select(offer =>
                    new { offer.Id, offer.Name, offer.Description, offer.UnitAmount, Currency = options.Value.Currency })))
            .WithTags("Catalog")
            .WithSummary("Lista os serviços e preços fixos publicados pelo servidor.");

        app.MapPost("/api/v1/checkouts", async (
                CreateCheckoutRequest request,
                HttpContext http,
                CheckoutService service,
                CancellationToken ct) =>
            {
                var idempotencyKey = http.Request.Headers["Idempotency-Key"].ToString();
                if (!Guid.TryParse(idempotencyKey, out var key))
                    return Results.Problem("Envie um UUID no cabeçalho Idempotency-Key.", statusCode: StatusCodes.Status400BadRequest);

                var result = await service.CreateAsync(key.ToString("N"), request, ct);
                return result.Value is not null
                    ? Results.Json(result.Value, statusCode: result.StatusCode)
                    : Results.Problem(result.Error, statusCode: result.StatusCode);
            })
            .RequireRateLimiting(CheckoutRateLimit)
            .WithTags("Checkout")
            .WithSummary("Cria um pedido pelo catálogo do servidor e retorna o link seguro do Checkout Pro.");

        app.MapPost("/webhooks/mercadopago", async (
                HttpContext http,
                PaymentWebhookService service,
                CancellationToken ct) =>
            {
                MercadoPagoWebhookPayload? payload;
                try
                {
                    payload = await JsonSerializer.DeserializeAsync<MercadoPagoWebhookPayload>(
                        http.Request.Body,
                        cancellationToken: ct);
                }
                catch (JsonException)
                {
                    return Results.BadRequest();
                }

                var type = http.Request.Query["type"].FirstOrDefault()
                    ?? http.Request.Query["topic"].FirstOrDefault()
                    ?? payload?.Type;
                if (!string.Equals(type, "order", StringComparison.OrdinalIgnoreCase))
                    return Results.Ok();

                var dataId = http.Request.Query["data.id"].FirstOrDefault() ?? payload?.Data?.Id;
                var signature = http.Request.Headers["x-signature"].ToString();
                var requestId = http.Request.Headers["x-request-id"].ToString();
                if (!service.ValidateSignature(signature, requestId, dataId))
                    return Results.Unauthorized();

                if (string.IsNullOrWhiteSpace(dataId))
                    return Results.BadRequest();

                var result = await service.ProcessAsync(dataId, ct);
                return result switch
                {
                    WebhookResult.Processed or WebhookResult.Ignored => Results.Ok(),
                    WebhookResult.NotReady or WebhookResult.TemporaryFailure => Results.StatusCode(StatusCodes.Status503ServiceUnavailable),
                    _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
                };
            })
            .WithTags("Webhooks")
            .WithSummary("Valida a assinatura, consulta a order no Mercado Pago e atualiza o pedido.");

        var admin = app.MapGroup("/api/v1/admin/orders")
            .WithTags("Admin");

        admin.MapGet("/", async (
                HttpContext http,
                PaymentStatus? status,
                CheckoutService service,
                IOptions<PaymentsAdminOptions> options,
                CancellationToken ct) =>
            {
                if (!IsValidAdminKey(http, options.Value.ApiKey))
                    return Results.Unauthorized();

                return Results.Ok(await service.ListOrdersAsync(status, ct));
            })
            .WithSummary("Lista pedidos e pagamentos para conferência e acompanhamento manual.");

        admin.MapPut("/{id:guid}/fulfillment", async (
                Guid id,
                FulfillmentRequest request,
                HttpContext http,
                CheckoutService service,
                IOptions<PaymentsAdminOptions> options,
                CancellationToken ct) =>
            {
                if (!IsValidAdminKey(http, options.Value.ApiKey))
                    return Results.Unauthorized();

                if (!Enum.TryParse<FulfillmentStatus>(request.Status, true, out var status)
                    || !Enum.IsDefined(status))
                    return Results.Problem("Status de atendimento inválido.", statusCode: StatusCodes.Status400BadRequest);

                try
                {
                    return await service.UpdateFulfillmentAsync(id, status, ct)
                        ? Results.NoContent()
                        : Results.NotFound();
                }
                catch (InvalidOperationException ex)
                {
                    return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
                }
            })
            .WithSummary("Registra o início ou a conclusão do serviço após pagamento aprovado.");
    }

    private static bool IsValidAdminKey(HttpContext http, string expected)
    {
        if (string.IsNullOrWhiteSpace(expected))
            return false;

        var supplied = http.Request.Headers["X-Payments-Admin-Key"].ToString();
        var actualBytes = Encoding.UTF8.GetBytes(supplied);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        return actualBytes.Length == expectedBytes.Length
            && CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }

    public sealed record FulfillmentRequest(string Status);
    private sealed record MercadoPagoWebhookPayload(
        [property: JsonPropertyName("type")] string? Type,
        [property: JsonPropertyName("data")] MercadoPagoWebhookData? Data);
    private sealed record MercadoPagoWebhookData([property: JsonPropertyName("id")] JsonElement RawId)
    {
        public string Id => RawId.ValueKind == JsonValueKind.String ? RawId.GetString() ?? string.Empty : RawId.ToString();
    }
}
