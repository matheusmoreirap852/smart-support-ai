using Microsoft.Extensions.Options;
using SmartSupport.Payments.Configuration;

namespace SmartSupport.Payments.Services;

public sealed class ServiceCatalog
{
    private readonly IReadOnlyDictionary<string, ServiceOfferOptions> _offers;

    public ServiceCatalog(IOptions<PaymentOptions> options)
    {
        var offers = options.Value.Catalog;
        if (!string.Equals(options.Value.Currency, "BRL", StringComparison.Ordinal))
            throw new InvalidOperationException("Este MVP aceita somente preços em BRL.");
        if (offers.Any(offer =>
                string.IsNullOrWhiteSpace(offer.Id)
                || string.IsNullOrWhiteSpace(offer.Name)
                || string.IsNullOrWhiteSpace(offer.Description)
                || offer.UnitAmount <= 0
                || decimal.Round(offer.UnitAmount, 2) != offer.UnitAmount))
            throw new InvalidOperationException("Cada serviço precisa de id, nome, descrição e preço positivo com até duas casas decimais.");

        if (offers.Select(offer => offer.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != offers.Count)
            throw new InvalidOperationException("Os ids dos serviços no catálogo devem ser únicos.");

        _offers = offers.ToDictionary(offer => offer.Id, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<ServiceOfferOptions> List() =>
        _offers.Values.OrderBy(offer => offer.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public bool TryGet(string id, out ServiceOfferOptions offer) =>
        _offers.TryGetValue(id, out offer!);
}
