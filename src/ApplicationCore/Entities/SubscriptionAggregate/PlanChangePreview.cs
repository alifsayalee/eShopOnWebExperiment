using System;

namespace Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate;

/// <summary>
/// The previewed cost of a plan change (UC3), shown to the customer before they confirm. The
/// <see cref="Token"/> captures the basis of the preview so the service can reject a stale confirm
/// (price/proration changed between preview and commit) rather than silently charging a different
/// amount (plan UC3 failure scenarios / §6 Phase 4).
/// </summary>
public class PlanChangePreview
{
    public int SubscriptionId { get; init; }

    public string CurrentPlanHandle { get; init; } = string.Empty;

    public string TargetPlanHandle { get; init; } = string.Empty;

    /// <summary>True = apply now with proration; false = at next renewal without proration.</summary>
    public bool Immediate { get; init; }

    /// <summary>
    /// The prorated amount due now for an immediate change, in the major currency unit. Zero for an
    /// at-renewal change. Positive means a charge; the provider nets any credit into this figure.
    /// </summary>
    public decimal ProrationAmount { get; init; }

    /// <summary>The recurring price of the target plan, in the major currency unit.</summary>
    public decimal NewPlanPrice { get; init; }

    public string Currency { get; init; } = "USD";

    /// <summary>When the change takes effect — now (immediate) or the next period boundary (at renewal).</summary>
    public DateTimeOffset? EffectiveDate { get; init; }

    /// <summary>
    /// Opaque, deterministic signature of the preview basis. The confirm call must echo this back; a
    /// mismatch against a freshly recomputed preview means the basis moved and the commit is rejected.
    /// </summary>
    public string Token { get; init; } = string.Empty;
}
