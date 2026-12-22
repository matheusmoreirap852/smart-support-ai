using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using SmartSupport.Payments.Configuration;
using SmartSupport.Payments.Domain;
using SmartSupport.Payments.Services;

namespace SmartSupport.UnitTests.Payments;

public class PaymentServiceTests
{
    [Fact]
    public void WebhookSignature_ShouldAcceptMercadoPagoManifest()
    {
        const string secret = "local-webhook-secret";
        const string timestamp = "1704908010";
        const string requestId = "request-123";
        const string dataId = "987654";
        var manifest = $"id:{dataId};request-id:{requestId};ts:{timestamp};";
        var hash = Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes(manifest))).ToLowerInvariant();

        MercadoPagoWebhookSignature.IsValid($"ts={timestamp},v1={hash}", requestId, dataId, secret)
            .Should().BeTrue();
    }

    [Fact]
    public void WebhookSignature_ShouldRejectTamperedRequestId()
    {
        const string secret = "local-webhook-secret";
        const string timestamp = "1704908010";
        const string requestId = "request-123";
        const string dataId = "987654";
        var manifest = $"id:{dataId};request-id:{requestId};ts:{timestamp};";
        var hash = Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes(manifest))).ToLowerInvariant();

        MercadoPagoWebhookSignature.IsValid($"ts={timestamp},v1={hash}", "tampered", dataId, secret)
            .Should().BeFalse();
    }

    [Fact]
    public void Catalog_ShouldExposeConfiguredServerPrice()
    {
        var catalog = new ServiceCatalog(Options.Create(new PaymentOptions
        {
            Catalog =
            [
                new ServiceOfferOptions
                {
                    Id = "support-review",
                    Name = "Revisão de suporte",
                    Description = "Análise inicial do fluxo de atendimento.",
                    UnitAmount = 125.50m
                }
            ]
        }));

        catalog.TryGet("SUPPORT-REVIEW", out var offer).Should().BeTrue();
        offer.UnitAmount.Should().Be(125.50m);
    }

    [Fact]
    public void Fulfillment_ShouldRequireApprovedPayment()
    {
        var order = NewOrder();

        var act = () => order.SetFulfillment(FulfillmentStatus.InProgress, DateTimeOffset.UtcNow);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ApprovedOrder_ShouldOnlyMoveToRefundOrChargeback()
    {
        var order = NewOrder();
        order.ApplyProviderStatus(PaymentStatus.Approved, [new("PAY1", "processed", "accredited", 125.50m)], DateTimeOffset.UtcNow);
        order.ApplyProviderStatus(PaymentStatus.Pending, [], DateTimeOffset.UtcNow);
        order.Status.Should().Be(PaymentStatus.Approved);

        order.ApplyProviderStatus(PaymentStatus.Refunded, [], DateTimeOffset.UtcNow);
        order.Status.Should().Be(PaymentStatus.Refunded);
    }

    private static PaymentOrder NewOrder() =>
        PaymentOrder.Create(
            Guid.NewGuid(),
            Guid.NewGuid().ToString("N"),
            new string('a', 64),
            "support-review",
            "Revisão de suporte",
            "buyer@example.test",
            125.50m,
            "BRL",
            DateTimeOffset.UtcNow);
}
