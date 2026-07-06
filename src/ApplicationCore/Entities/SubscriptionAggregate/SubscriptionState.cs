using System;

namespace Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate;

/// <summary>
/// The provider-agnostic subscription states this integration reasons about. The billing provider
/// exposes states as strings; the billing client normalizes them to these lower-case values so the
/// domain can validate lifecycle transitions (UC4) without depending on any provider enum.
/// </summary>
public static class SubscriptionState
{
    public const string Trialing = "trialing";
    public const string Active = "active";
    public const string Paused = "on_hold";
    public const string PastDue = "past_due";
    public const string Canceled = "canceled";
    public const string Expired = "expired";
    public const string Unknown = "unknown";

    /// <summary>True when the subscription is in a state that can still be billed / managed.</summary>
    public static bool IsLive(string? state) =>
        !string.IsNullOrWhiteSpace(state) &&
        !string.Equals(state, Canceled, StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(state, Expired, StringComparison.OrdinalIgnoreCase);
}
