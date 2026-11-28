using System.Text.RegularExpressions;
using SmartSupport.Domain.Common;

namespace SmartSupport.Domain.Tickets;

public enum TicketStatus { Open, Triaged, InProgress, Resolved, Closed }

public enum TicketPriority { Low, Medium, High, Critical }

public enum TicketCategory { Uncategorized, Billing, Technical, Account, FeatureRequest, Other }

/// <summary>Value object: imutável, comparado por valor e sempre válido.</summary>
public sealed partial record CustomerEmail
{
    public string Value { get; }

    private CustomerEmail(string value) => Value = value;

    public static CustomerEmail Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !EmailRegex().IsMatch(value.Trim()))
            throw new DomainException("E-mail do cliente inválido.");
        return new CustomerEmail(value.Trim().ToLowerInvariant());
    }

    public override string ToString() => Value;

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailRegex();
}

public sealed record TicketCreated(Guid TicketId, string Title, string Description, string CustomerEmail) : DomainEvent;

public sealed record TicketTriaged(Guid TicketId, TicketCategory Category, TicketPriority Priority, double Confidence) : DomainEvent;

public sealed record TicketResolved(Guid TicketId, string Resolution) : DomainEvent;
