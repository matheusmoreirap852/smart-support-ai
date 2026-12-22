using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using SmartSupport.Payments.Configuration;
using SmartSupport.Payments.Domain;

namespace SmartSupport.Payments.Services;

/// <summary>
/// Checkout Pro pela API de Orders (POST e GET /v1/orders). A API de Preferences está em descontinuação.
/// </summary>
public sealed class MercadoPagoClient(HttpClient http, IOptions<MercadoPagoOptions> mercadoPagoOptions)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly MercadoPagoOptions _options = mercadoPagoOptions.Value;

    public async Task<MercadoPagoCheckout> CreateOrderAsync(PaymentOrder order, CancellationToken ct)
    {
        if (!IsHttps(_options.SuccessUrl) || !IsHttps(_options.PendingUrl) || !IsHttps(_options.FailureUrl))
            throw new MercadoPagoConfigurationException("Configure as URLs HTTPS de retorno do checkout (SuccessUrl, PendingUrl e FailureUrl).");

        // A API de Orders recebe valores como texto, com ponto decimal.
        var amount = order.Amount.ToString("F2", CultureInfo.InvariantCulture);
        var body = new CreateOrderRequest(
            "online",
            "manual",
            amount,
            order.Id.ToString("N"),
            new OrderPayer(order.CustomerEmail),
            [new OrderItem(order.OfferName, amount, 1)],
            new OrderConfig(new OrderOnlineConfig(_options.SuccessUrl, _options.PendingUrl, _options.FailureUrl, "approved")));

        using var message = CreateRequest(HttpMethod.Post, "v1/orders");
        // O id do pedido como chave de idempotência: repetir a chamada devolve a mesma order.
        message.Headers.Add("X-Idempotency-Key", order.Id.ToString());
        message.Content = JsonContent.Create(body, options: JsonOptions);

        using var response = await http.SendAsync(message, ct);
        var created = await ReadAsync(response, ct);
        if (string.IsNullOrWhiteSpace(created.Id)
            || !Uri.TryCreate(created.CheckoutUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps)
            throw new MercadoPagoApiException((int)response.StatusCode, "O Mercado Pago retornou dados de checkout inválidos.");

        return new MercadoPagoCheckout(created.Id, uri.AbsoluteUri);
    }

    public async Task<MercadoPagoOrder?> GetOrderAsync(string orderId, CancellationToken ct)
    {
        using var message = CreateRequest(HttpMethod.Get, $"v1/orders/{Uri.EscapeDataString(orderId)}");
        using var response = await http.SendAsync(message, ct);
        return response.StatusCode == HttpStatusCode.NotFound ? null : await ReadAsync(response, ct);
    }

    private static async Task<MercadoPagoOrder> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
            throw new MercadoPagoApiException((int)response.StatusCode, "O Mercado Pago recusou a requisição.");

        try
        {
            return await response.Content.ReadFromJsonAsync<MercadoPagoOrder>(JsonOptions, ct)
                ?? throw new MercadoPagoApiException((int)response.StatusCode, "O Mercado Pago retornou uma resposta vazia.");
        }
        catch (JsonException)
        {
            throw new MercadoPagoApiException((int)response.StatusCode, "O Mercado Pago retornou uma resposta inesperada.");
        }
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        if (string.IsNullOrWhiteSpace(_options.AccessToken))
            throw new MercadoPagoConfigurationException("O token de acesso do Mercado Pago não foi configurado.");

        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.AccessToken);
        return request;
    }

    private static bool IsHttps(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    private sealed record CreateOrderRequest(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("processing_mode")] string ProcessingMode,
        [property: JsonPropertyName("total_amount")] string TotalAmount,
        [property: JsonPropertyName("external_reference")] string ExternalReference,
        [property: JsonPropertyName("payer")] OrderPayer Payer,
        [property: JsonPropertyName("items")] IReadOnlyList<OrderItem> Items,
        [property: JsonPropertyName("config")] OrderConfig Config);

    private sealed record OrderPayer([property: JsonPropertyName("email")] string Email);

    private sealed record OrderItem(
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("unit_price")] string UnitPrice,
        [property: JsonPropertyName("quantity")] int Quantity);

    private sealed record OrderConfig([property: JsonPropertyName("online")] OrderOnlineConfig Online);

    private sealed record OrderOnlineConfig(
        [property: JsonPropertyName("success_url")] string SuccessUrl,
        [property: JsonPropertyName("pending_url")] string PendingUrl,
        [property: JsonPropertyName("failure_url")] string FailureUrl,
        [property: JsonPropertyName("auto_return")] string AutoReturn);
}

public sealed record MercadoPagoCheckout(string OrderId, string CheckoutUrl);

public sealed class MercadoPagoOrder
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    [JsonPropertyName("external_reference")]
    public string? ExternalReference { get; init; }

    [JsonPropertyName("total_amount")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public decimal TotalAmount { get; init; }

    [JsonPropertyName("currency")]
    public string? Currency { get; init; }

    [JsonPropertyName("user_id")]
    public JsonElement UserId { get; init; }

    [JsonPropertyName("checkout_url")]
    public string? CheckoutUrl { get; init; }

    [JsonPropertyName("transactions")]
    public MercadoPagoTransactions? Transactions { get; init; }

    /// <summary>Id da conta que recebe. Vem como texto ou número.</summary>
    public string SellerId => UserId.ValueKind == JsonValueKind.Undefined ? string.Empty : UserId.ToString();

    public PaymentStatus ToPaymentStatus() =>
        Transactions?.Chargebacks is { Count: > 0 }
            ? PaymentStatus.ChargedBack
            : Status.ToLowerInvariant() switch
            {
                "processed" => PaymentStatus.Approved, // inclui reembolso parcial (status_detail partially_refunded)
                "failed" => PaymentStatus.Rejected,
                "canceled" or "cancelled" or "expired" => PaymentStatus.Cancelled,
                "refunded" => PaymentStatus.Refunded,
                "charged_back" => PaymentStatus.ChargedBack,
                _ => PaymentStatus.Pending // created, processing e action_required
            };
}

public sealed class MercadoPagoTransactions
{
    [JsonPropertyName("payments")]
    public List<MercadoPagoPayment>? Payments { get; init; }

    [JsonPropertyName("chargebacks")]
    public List<JsonElement>? Chargebacks { get; init; }
}

public sealed class MercadoPagoPayment
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    [JsonPropertyName("status_detail")]
    public string? StatusDetail { get; init; }

    [JsonPropertyName("amount")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public decimal Amount { get; init; }
}

public sealed class MercadoPagoConfigurationException(string message) : Exception(message);

public sealed class MercadoPagoApiException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
