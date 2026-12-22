using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SmartSupport.Payments.Configuration;
using SmartSupport.Payments.Domain;
using SmartSupport.Payments.Persistence;

namespace SmartSupport.Payments.Services;

public sealed class CheckoutService(
    PaymentsDbContext db,
    ServiceCatalog catalog,
    MercadoPagoClient mercadoPago,
    IOptions<PaymentOptions> paymentOptions,
    TimeProvider clock,
    ILogger<CheckoutService> logger)
{
    private readonly PaymentOptions _options = paymentOptions.Value;

    public async Task<CheckoutResult> CreateAsync(
        string idempotencyKey,
        CreateCheckoutRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.OfferId) || string.IsNullOrWhiteSpace(request.CustomerEmail))
            return CheckoutResult.Invalid("Informe o serviço e o e-mail do comprador.");
        if (!catalog.TryGet(request.OfferId, out var offer))
            return CheckoutResult.Invalid("Serviço não encontrado no catálogo.");

        var email = request.CustomerEmail.Trim();
        try
        {
            email = new MailAddress(email).Address;
        }
        catch (FormatException)
        {
            return CheckoutResult.Invalid("Informe um e-mail válido.");
        }
        if (email.Length > 254)
            return CheckoutResult.Invalid("O e-mail deve ter no máximo 254 caracteres.");

        var fingerprint = Fingerprint(offer.Id, email);
        var order = await db.Orders
            .Include(x => x.Transactions)
            .SingleOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, ct);

        if (order is not null)
        {
            if (!string.Equals(order.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                return CheckoutResult.Conflict("A chave de idempotência já foi usada em outra compra.");
            if (order.CheckoutUrl is not null)
                return CheckoutResult.Success(ToResponse(order));
        }
        else
        {
            order = PaymentOrder.Create(
                Guid.NewGuid(),
                idempotencyKey,
                fingerprint,
                offer.Id,
                offer.Name,
                email,
                offer.UnitAmount,
                _options.Currency,
                clock.GetUtcNow());

            db.Orders.Add(order);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex)
            {
                logger.LogWarning(ex, "Pedido repetido com a mesma chave de idempotência.");
                return CheckoutResult.Conflict("Esta compra já está sendo processada. Tente novamente.");
            }
        }

        try
        {
            var checkout = await mercadoPago.CreateOrderAsync(order, ct);
            order.SetCheckout(checkout.OrderId, checkout.CheckoutUrl, clock.GetUtcNow());
            await db.SaveChangesAsync(ct);
            return CheckoutResult.Success(ToResponse(order));
        }
        catch (MercadoPagoConfigurationException ex)
        {
            logger.LogError("{Message}", ex.Message);
            return CheckoutResult.Unavailable("O serviço de pagamentos ainda não está configurado.");
        }
        catch (MercadoPagoApiException ex)
        {
            logger.LogError("Mercado Pago recusou a criação do checkout com HTTP {StatusCode}.", ex.StatusCode);
            return CheckoutResult.GatewayError("Não foi possível iniciar o checkout. Tente novamente.");
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Falha de comunicação ao criar checkout no Mercado Pago.");
            return CheckoutResult.GatewayError("Não foi possível conectar ao Mercado Pago. Tente novamente.");
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Tempo esgotado ao criar checkout no Mercado Pago.");
            return CheckoutResult.GatewayError("O Mercado Pago demorou para responder. Tente novamente.");
        }
    }

    public async Task<IReadOnlyList<AdminOrderDto>> ListOrdersAsync(PaymentStatus? status, CancellationToken ct)
    {
        var query = db.Orders.AsNoTracking().Include(order => order.Transactions).AsQueryable();
        if (status is not null)
            query = query.Where(order => order.Status == status);

        return await query
            .OrderByDescending(order => order.CreatedAt)
            .Take(100)
            .Select(order => new AdminOrderDto(
                order.Id,
                order.OfferName,
                order.CustomerEmail,
                order.Amount,
                order.Currency,
                order.Status,
                order.Fulfillment,
                order.CreatedAt,
                order.UpdatedAt,
                order.Transactions.Select(transaction => new PaymentTransactionDto(
                    transaction.ProviderPaymentId,
                    transaction.Status,
                    transaction.StatusDetail,
                    transaction.Amount,
                    transaction.Currency,
                    transaction.UpdatedAt)).ToList()))
            .ToListAsync(ct);
    }

    public async Task<bool> UpdateFulfillmentAsync(
        Guid orderId,
        FulfillmentStatus fulfillment,
        CancellationToken ct)
    {
        var order = await db.Orders.SingleOrDefaultAsync(x => x.Id == orderId, ct);
        if (order is null)
            return false;

        order.SetFulfillment(fulfillment, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static CheckoutResponse ToResponse(PaymentOrder order) =>
        new(order.Id, order.OfferName, order.Amount, order.Currency, order.Status, order.CheckoutUrl!);

    private static string Fingerprint(string offerId, string email)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{offerId.Trim().ToLowerInvariant()}|{email.ToLowerInvariant()}"));
        return Convert.ToHexString(bytes);
    }
}

public sealed record CreateCheckoutRequest(string OfferId, string CustomerEmail);

public sealed record CheckoutResponse(
    Guid OrderId,
    string ServiceName,
    decimal Amount,
    string Currency,
    PaymentStatus Status,
    string CheckoutUrl);

public sealed record CheckoutResult(int StatusCode, CheckoutResponse? Value, string? Error)
{
    public static CheckoutResult Success(CheckoutResponse value) => new(StatusCodes.Status201Created, value, null);
    public static CheckoutResult Invalid(string error) => new(StatusCodes.Status400BadRequest, null, error);
    public static CheckoutResult Conflict(string error) => new(StatusCodes.Status409Conflict, null, error);
    public static CheckoutResult Unavailable(string error) => new(StatusCodes.Status503ServiceUnavailable, null, error);
    public static CheckoutResult GatewayError(string error) => new(StatusCodes.Status502BadGateway, null, error);
}

public sealed record AdminOrderDto(
    Guid Id,
    string ServiceName,
    string CustomerEmail,
    decimal Amount,
    string Currency,
    PaymentStatus PaymentStatus,
    FulfillmentStatus Fulfillment,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<PaymentTransactionDto> Transactions);

public sealed record PaymentTransactionDto(
    string PaymentId,
    string Status,
    string StatusDetail,
    decimal Amount,
    string Currency,
    DateTimeOffset UpdatedAt);
