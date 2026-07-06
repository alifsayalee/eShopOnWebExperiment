using System;

namespace Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate;

/// <summary>
/// A provider-agnostic snapshot of a customer's subscription as it currently stands in the billing
/// provider (the system of record — see plan §1.1). This is a read model, not a persisted aggregate:
/// the userId ↔ provider mapping is stateless and idempotent on the customer reference (plan §8).
/// </summary>
public class CustomerSubscription
{
    /// <summary>Provider-assigned subscription id.</summary>
    public int Id { get; init; }

    /// <summary>Provider-assigned customer id owning this subscription.</summary>
    public int CustomerId { get; init; }

    /// <summary>The stable eShopOnWeb user reference (email/username) linked to the provider customer.</summary>
    public string CustomerReference { get; init; } = string.Empty;

    /// <summary>Normalized lifecycle state (see <see cref="SubscriptionState"/>).</summary>
    public string State { get; init; } = SubscriptionState.Unknown;

    public string ProductHandle { get; init; } = string.Empty;

    public string ProductName { get; init; } = string.Empty;

    /// <summary>Recurring price in the major currency unit.</summary>
    public decimal Price { get; init; }

    public string Currency { get; init; } = "USD";

    /// <summary>When the current billing period ends — i.e. the next billing date.</summary>
    public DateTimeOffset? CurrentPeriodEndsAt { get; init; }

    /// <summary>When the subscription was canceled, if it has been.</summary>
    public DateTimeOffset? CanceledAt { get; init; }

    /// <summary>True when a delayed (end-of-period) cancellation has been scheduled but not yet applied.</summary>
    public bool CancelAtEndOfPeriod { get; init; }

    public bool IsActive =>
        string.Equals(State, SubscriptionState.Active, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(State, SubscriptionState.Trialing, StringComparison.OrdinalIgnoreCase);
}
