namespace Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate;

/// <summary>
/// A provider-agnostic description of the metered component used for pay-as-you-go usage (UC2).
/// The service verifies <see cref="IsMetered"/> before recording usage (plan UC2 preconditions).
/// </summary>
public class MeteredComponentInfo
{
    public int Id { get; init; }

    public string Handle { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    /// <summary>Provider component kind, normalized (e.g. <c>metered_component</c>).</summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>Provider pricing scheme, normalized (e.g. <c>per_unit</c>).</summary>
    public string? PricingScheme { get; init; }

    /// <summary>Unit price in the major currency unit, when the provider exposes it.</summary>
    public decimal? UnitPrice { get; init; }

    /// <summary>True when the component is of metered kind — required before usage can be recorded.</summary>
    public bool IsMetered { get; init; }
}
