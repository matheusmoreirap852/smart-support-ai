namespace SmartSupport.Payments.Domain;

public enum PaymentStatus
{
    CheckoutPending,
    Pending,
    Approved,
    Rejected,
    Cancelled,
    Refunded,
    ChargedBack
}

public enum FulfillmentStatus
{
    NotStarted,
    InProgress,
    Completed
}

public sealed class PaymentOrder
{
    private PaymentOrder() { }

    public Guid Id { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public string RequestFingerprint { get; private set; } = string.Empty;
    public string OfferId { get; private set; } = string.Empty;
    public string OfferName { get; private set; } = string.Empty;
    public string CustomerEmail { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "BRL";
    public string? ProviderOrderId { get; private set; }
    public string? CheckoutUrl { get; private set; }
    public PaymentStatus Status { get; private set; }
    public FulfillmentStatus Fulfillment { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public List<PaymentTransaction> Transactions { get; private set; } = [];

    public static PaymentOrder Create(
        Guid id,
        string idempotencyKey,
        string requestFingerprint,
        string offerId,
        string offerName,
        string customerEmail,
        decimal amount,
        string currency,
        DateTimeOffset now) =>
        new()
        {
            Id = id,
            IdempotencyKey = idempotencyKey,
            RequestFingerprint = requestFingerprint,
            OfferId = offerId,
            OfferName = offerName,
            CustomerEmail = customerEmail,
            Amount = amount,
            Currency = currency,
            Status = PaymentStatus.CheckoutPending,
            Fulfillment = FulfillmentStatus.NotStarted,
            CreatedAt = now,
            UpdatedAt = now
        };

    public void SetCheckout(string providerOrderId, string checkoutUrl, DateTimeOffset now)
    {
        ProviderOrderId = providerOrderId;
        CheckoutUrl = checkoutUrl;
        Status = PaymentStatus.Pending;
        UpdatedAt = now;
    }

    /// <summary>
    /// Aplica a situação atual da order no Mercado Pago. Um pedido aprovado só muda para reembolsado ou
    /// contestado, para que notificações fora de ordem não desfaçam a confirmação.
    /// </summary>
    public void ApplyProviderStatus(PaymentStatus status, IEnumerable<ProviderPayment> payments, DateTimeOffset now)
    {
        foreach (var payment in payments)
        {
            var transaction = Transactions.SingleOrDefault(x => x.ProviderPaymentId == payment.Id);
            if (transaction is null)
                Transactions.Add(PaymentTransaction.Create(Id, payment.Id, payment.Status, payment.StatusDetail, payment.Amount, Currency, now));
            else
                transaction.Update(payment.Status, payment.StatusDetail, payment.Amount, now);
        }

        if (CanMoveTo(status))
            Status = status;
        UpdatedAt = now;
    }

    public void SetFulfillment(FulfillmentStatus fulfillment, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Approved)
            throw new InvalidOperationException("O serviço só pode ser iniciado após a confirmação do pagamento.");
        if (fulfillment < Fulfillment)
            throw new InvalidOperationException("O andamento do serviço não pode retroceder.");

        Fulfillment = fulfillment;
        UpdatedAt = now;
    }

    private bool CanMoveTo(PaymentStatus next) => Status switch
    {
        PaymentStatus.ChargedBack => false,
        PaymentStatus.Refunded => next == PaymentStatus.ChargedBack,
        PaymentStatus.Approved => next is PaymentStatus.Refunded or PaymentStatus.ChargedBack,
        _ => true
    };
}

/// <summary>Pagamento (tentativa) dentro da order do Mercado Pago, com o status original do provedor.</summary>
public sealed record ProviderPayment(string Id, string Status, string? StatusDetail, decimal Amount);

public sealed class PaymentTransaction
{
    private PaymentTransaction() { }

    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public string ProviderPaymentId { get; private set; } = string.Empty;
    public string Status { get; private set; } = string.Empty;
    public string StatusDetail { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; private set; }
    public PaymentOrder Order { get; private set; } = null!;

    public static PaymentTransaction Create(
        Guid orderId,
        string providerPaymentId,
        string status,
        string? statusDetail,
        decimal amount,
        string currency,
        DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            OrderId = orderId,
            ProviderPaymentId = providerPaymentId,
            Status = status,
            StatusDetail = NormalizeStatusDetail(statusDetail),
            Amount = amount,
            Currency = currency,
            UpdatedAt = now
        };

    public void Update(string status, string? statusDetail, decimal amount, DateTimeOffset now)
    {
        Status = status;
        StatusDetail = NormalizeStatusDetail(statusDetail);
        Amount = amount;
        UpdatedAt = now;
    }

    private static string NormalizeStatusDetail(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty : value.Length > 200 ? value[..200] : value;
}
