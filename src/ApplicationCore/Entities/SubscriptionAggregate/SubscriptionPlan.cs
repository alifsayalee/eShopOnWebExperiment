namespace Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate;

/// <summary>
/// A provider-agnostic view of a subscribable recurring plan (a billing-provider "product").
/// Normalized by the billing client so nothing above the Infrastructure seam sees provider types.
/// </summary>
public class SubscriptionPlan
{
    /// <summary>The stable product handle (e.g. <c>eshop-pro</c>), used to enroll and change plans.</summary>
    public string Handle { get; init; } = string.Empty;

    /// <summary>The provider-assigned product id.</summary>
    public int ProductId { get; init; }

    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    /// <summary>Recurring price expressed in the major currency unit (e.g. 299.00).</summary>
    public decimal Price { get; init; }

    public string Currency { get; init; } = "USD";

    /// <summary>Billing interval count (e.g. 1).</summary>
    public int Interval { get; init; }

    /// <summary>Billing interval unit (e.g. <c>month</c>).</summary>
    public string IntervalUnit { get; init; } = string.Empty;

    /// <summary>Whether the plan requires a stored payment method to subscribe.</summary>
    public bool RequiresPaymentMethod { get; init; }

    /// <summary>Human-readable interval label, e.g. "month" or "3 months".</summary>
    public string BillingIntervalLabel =>
        Interval <= 1 ? IntervalUnit : $"{Interval} {IntervalUnit}s";
}
