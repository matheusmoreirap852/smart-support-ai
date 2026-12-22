namespace SmartSupport.Payments.Configuration;

public sealed class PaymentOptions
{
    public const string SectionName = "Payments";

    public string Currency { get; set; } = "BRL";
    public List<ServiceOfferOptions> Catalog { get; set; } = [];
}

public sealed class ServiceOfferOptions
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal UnitAmount { get; set; }
}

public sealed class MercadoPagoOptions
{
    public const string SectionName = "MercadoPago";

    /// <summary>
    /// O token define o ambiente. O de teste do Checkout Pro também começa com APP_USR-, igual ao de produção,
    /// então o prefixo não serve para diferenciar os dois.
    /// </summary>
    public string AccessToken { get; set; } = string.Empty;
    public string WebhookSecret { get; set; } = string.Empty;
    public string SuccessUrl { get; set; } = string.Empty;
    public string PendingUrl { get; set; } = string.Empty;
    public string FailureUrl { get; set; } = string.Empty;
    /// <summary>User ID da conta que recebe; em teste, o da conta vendedora de teste.</summary>
    public string CollectorId { get; set; } = string.Empty;
}

public sealed class PaymentsAdminOptions
{
    public const string SectionName = "PaymentsAdmin";

    public string ApiKey { get; set; } = string.Empty;
}
