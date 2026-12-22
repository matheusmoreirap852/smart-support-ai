using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartSupport.Payments.Configuration;
using SmartSupport.Payments.Domain;
using SmartSupport.Payments.Persistence;
using SmartSupport.Payments.Services;

namespace SmartSupport.UnitTests.Payments;

/// <summary>Fluxo completo com a API de Orders simulada: cria o checkout e confirma pelo webhook.</summary>
public class MercadoPagoOrderFlowTests
{
    private const string ProviderOrderId = "ORD01J49MMW3SSBK5PSV3DFR32959";
    private const string SellerId = "12345";

    private sealed class FakeMercadoPago : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Calls { get; } = [];
        public string OrderJson { get; set; } = "{}";
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls.Add((request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct)));
            var json = request.Method == HttpMethod.Post
                ? $$"""{"id":"{{ProviderOrderId}}","status":"created","checkout_url":"https://www.mercadopago.com.br/checkout/v1/redirect?order_id={{ProviderOrderId}}"}"""
                : OrderJson;
            return new HttpResponseMessage(Status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class Fixture
    {
        private readonly string _database = Guid.NewGuid().ToString();
        private readonly IOptions<MercadoPagoOptions> _options = Options.Create(new MercadoPagoOptions
        {
            AccessToken = "APP_USR-token-de-teste",
            CollectorId = SellerId,
            SuccessUrl = "https://example.test/ok",
            PendingUrl = "https://example.test/pendente",
            FailureUrl = "https://example.test/falha"
        });

        public FakeMercadoPago Api { get; } = new();

        public PaymentsDbContext NewDb() =>
            new(new DbContextOptionsBuilder<PaymentsDbContext>().UseInMemoryDatabase(_database).Options);

        private MercadoPagoClient Client() =>
            new(new HttpClient(Api, false) { BaseAddress = new Uri("https://api.mercadopago.com/") }, _options);

        public async Task<CheckoutResult> CheckoutAsync(string key = "k1")
        {
            var payments = Options.Create(new PaymentOptions
            {
                Catalog = [new ServiceOfferOptions { Id = "review", Name = "Revisão", Description = "Teste", UnitAmount = 1234.5m }]
            });
            await using var db = NewDb();
            return await new CheckoutService(db, new ServiceCatalog(payments), Client(), payments, TimeProvider.System,
                NullLogger<CheckoutService>.Instance).CreateAsync(key, new CreateCheckoutRequest("review", "buyer@example.test"), default);
        }

        // Contexto novo a cada notificação, como em uma requisição real.
        public async Task<WebhookResult> NotifyAsync()
        {
            await using var db = NewDb();
            return await new PaymentWebhookService(db, Client(), _options, TimeProvider.System,
                NullLogger<PaymentWebhookService>.Instance).ProcessAsync(ProviderOrderId, default);
        }

        public async Task<PaymentOrder> LoadAsync()
        {
            await using var db = NewDb();
            return await db.Orders.Include(x => x.Transactions).SingleAsync();
        }

        public void OrderIs(Guid orderId, string status, string amount = "1234.50", string seller = SellerId, string chargebacks = "[]") =>
            Api.OrderJson = $$"""
                {"id":"{{ProviderOrderId}}","status":"{{status}}","external_reference":"{{orderId:N}}","total_amount":"{{amount}}",
                 "currency":"BRL","user_id":"{{seller}}","transactions":{"chargebacks":{{chargebacks}},
                 "payments":[{"id":"PAY01","amount":"{{amount}}","status":"{{status}}","status_detail":"accredited"}]} }
                """;
    }

    [Fact]
    public async Task Checkout_sends_order_and_accepts_app_usr_test_token()
    {
        var fixture = new Fixture();

        var result = await fixture.CheckoutAsync();

        result.StatusCode.Should().Be(201);
        result.Value!.CheckoutUrl.Should().Contain(ProviderOrderId);
        var (request, body) = fixture.Api.Calls.Single();
        request.RequestUri!.AbsolutePath.Should().Be("/v1/orders");
        request.Headers.GetValues("X-Idempotency-Key").Single().Should().Be(result.Value.OrderId.ToString());
        using var json = JsonDocument.Parse(body);
        json.RootElement.GetProperty("type").GetString().Should().Be("online");
        json.RootElement.GetProperty("processing_mode").GetString().Should().Be("manual");
        json.RootElement.GetProperty("total_amount").GetString().Should().Be("1234.50");
        json.RootElement.GetProperty("items")[0].GetProperty("unit_price").GetString().Should().Be("1234.50");
        json.RootElement.GetProperty("config").GetProperty("online").GetProperty("auto_return").GetString().Should().Be("approved");
    }

    [Fact]
    public async Task Same_idempotency_key_reuses_checkout()
    {
        var fixture = new Fixture();
        var first = await fixture.CheckoutAsync();
        var second = await fixture.CheckoutAsync();

        second.Value!.OrderId.Should().Be(first.Value!.OrderId);
        fixture.Api.Calls.Should().HaveCount(1);
    }

    [Fact]
    public async Task Repeated_webhook_approves_order_once_then_refunds()
    {
        var fixture = new Fixture();
        var orderId = (await fixture.CheckoutAsync()).Value!.OrderId;

        fixture.OrderIs(orderId, "processed");
        (await fixture.NotifyAsync()).Should().Be(WebhookResult.Processed);
        (await fixture.NotifyAsync()).Should().Be(WebhookResult.Processed);
        var approved = await fixture.LoadAsync();
        approved.Status.Should().Be(PaymentStatus.Approved);
        approved.Transactions.Should().ContainSingle().Which.ProviderPaymentId.Should().Be("PAY01");

        fixture.OrderIs(orderId, "refunded");
        await fixture.NotifyAsync();
        (await fixture.LoadAsync()).Status.Should().Be(PaymentStatus.Refunded);
    }

    [Theory]
    [InlineData("1.00", SellerId)]
    [InlineData("1234.50", "999")]
    public async Task Webhook_ignores_order_with_other_amount_or_seller(string amount, string seller)
    {
        var fixture = new Fixture();
        var orderId = (await fixture.CheckoutAsync()).Value!.OrderId;
        fixture.OrderIs(orderId, "processed", amount, seller);

        (await fixture.NotifyAsync()).Should().Be(WebhookResult.Ignored);
        (await fixture.LoadAsync()).Status.Should().Be(PaymentStatus.Pending);
    }

    [Fact]
    public async Task Chargeback_marks_order_as_charged_back()
    {
        var fixture = new Fixture();
        var orderId = (await fixture.CheckoutAsync()).Value!.OrderId;
        fixture.OrderIs(orderId, "processed", chargebacks: """[{"id":"CBK01","status":"in_process"}]""");

        await fixture.NotifyAsync();
        (await fixture.LoadAsync()).Status.Should().Be(PaymentStatus.ChargedBack);
    }

    [Fact]
    public async Task Provider_error_asks_for_retry()
    {
        var fixture = new Fixture();
        await fixture.CheckoutAsync();
        fixture.Api.Status = HttpStatusCode.InternalServerError;

        (await fixture.NotifyAsync()).Should().Be(WebhookResult.TemporaryFailure);
    }
}
