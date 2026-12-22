using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SmartSupport.Payments.Configuration;
using SmartSupport.Payments.Domain;
using SmartSupport.Payments.Persistence;

namespace SmartSupport.Payments.Services;

public sealed class PaymentWebhookService(
    PaymentsDbContext db,
    MercadoPagoClient mercadoPago,
    IOptions<MercadoPagoOptions> mercadoPagoOptions,
    TimeProvider clock,
    ILogger<PaymentWebhookService> logger)
{
    private readonly MercadoPagoOptions _options = mercadoPagoOptions.Value;

    public bool ValidateSignature(string? signature, string? requestId, string? dataId) =>
        MercadoPagoWebhookSignature.IsValid(signature, requestId, dataId, _options.WebhookSecret);

    public async Task<WebhookResult> ProcessAsync(string providerOrderId, CancellationToken ct)
    {
        MercadoPagoOrder? providerOrder;
        try
        {
            providerOrder = await mercadoPago.GetOrderAsync(providerOrderId, ct);
        }
        catch (MercadoPagoConfigurationException)
        {
            return WebhookResult.NotReady;
        }
        catch (MercadoPagoApiException ex)
        {
            logger.LogError("Mercado Pago não confirmou o webhook; consulta retornou HTTP {StatusCode}.", ex.StatusCode);
            return WebhookResult.TemporaryFailure;
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Falha consultando a order notificada no Mercado Pago.");
            return WebhookResult.TemporaryFailure;
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Tempo esgotado ao consultar a order notificada no Mercado Pago.");
            return WebhookResult.TemporaryFailure;
        }

        if (providerOrder is null || !Guid.TryParseExact(providerOrder.ExternalReference, "N", out var orderId))
        {
            logger.LogWarning("Notificação de order sem pedido externo válido.");
            return WebhookResult.Ignored;
        }

        var order = await db.Orders
            .Include(x => x.Transactions)
            .SingleOrDefaultAsync(x => x.Id == orderId, ct);
        if (order is null)
        {
            logger.LogWarning("Order notificada para pedido inexistente {OrderId}.", orderId);
            return WebhookResult.Ignored;
        }

        if (!string.Equals(providerOrder.Id, providerOrderId, StringComparison.OrdinalIgnoreCase)
            || (order.ProviderOrderId is not null
                && !string.Equals(providerOrder.Id, order.ProviderOrderId, StringComparison.OrdinalIgnoreCase))
            || providerOrder.TotalAmount != order.Amount
            || (providerOrder.Currency is not null
                && !string.Equals(providerOrder.Currency, order.Currency, StringComparison.Ordinal))
            || (_options.CollectorId.Length > 0
                && !string.Equals(providerOrder.SellerId, _options.CollectorId, StringComparison.Ordinal)))
        {
            logger.LogError("Dados da order {ProviderOrderId} não correspondem ao pedido {OrderId}; pedido mantido inalterado.",
                providerOrderId, orderId);
            return WebhookResult.Ignored;
        }

        order.ApplyProviderStatus(
            providerOrder.ToPaymentStatus(),
            (providerOrder.Transactions?.Payments ?? []).Select(payment =>
                new ProviderPayment(payment.Id, payment.Status, payment.StatusDetail, payment.Amount)),
            clock.GetUtcNow());
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            // Duas notificações da mesma order ao mesmo tempo: a nova tentativa do Mercado Pago resolve.
            logger.LogWarning(ex, "Conflito ao gravar o pagamento do pedido {OrderId}.", orderId);
            return WebhookResult.TemporaryFailure;
        }

        return WebhookResult.Processed;
    }
}

public enum WebhookResult
{
    Processed,
    Ignored,
    NotReady,
    TemporaryFailure
}
