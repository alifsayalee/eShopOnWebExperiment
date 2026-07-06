using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate;

namespace Microsoft.eShopWeb.ApplicationCore.Interfaces;

/// <summary>
/// The use-case surface for subscriptions (mirrors <see cref="IOrderService"/>). Orchestrates the
/// billing client, enforces domain validation, and publishes MediatR notifications on state changes.
/// Consumed by the Web storefront (cookie auth) and the PublicApi (JWT).
/// </summary>
public interface ISubscriptionService
{
    /// <summary>UC1 step 1 — the plans a customer can subscribe to.</summary>
    Task<IReadOnlyList<SubscriptionPlan>> ListPlansAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// UC1 — ensures a provider customer exists for the user (idempotent on <paramref name="userReference"/>),
    /// enrolls them in <paramref name="planHandle"/>, and publishes <c>SubscriptionActivated</c>. If an active
    /// subscription already exists for the user it is returned unchanged (no second enrollment).
    /// </summary>
    Task<CustomerSubscription> SubscribeAsync(string userReference, string email, string planHandle, CancellationToken cancellationToken = default);

    /// <summary>UC1 — the user's subscriptions, read from the provider (the system of record).</summary>
    Task<IReadOnlyList<CustomerSubscription>> GetMySubscriptionsAsync(string userReference, CancellationToken cancellationToken = default);

    /// <summary>Reads a single subscription (used to display state and to verify ownership before actions).</summary>
    Task<CustomerSubscription> GetSubscriptionAsync(int subscriptionId, CancellationToken cancellationToken = default);

    /// <summary>UC2 — the configured metered component (for display and metered-kind validation).</summary>
    Task<MeteredComponentInfo> GetMeteredComponentAsync(CancellationToken cancellationToken = default);

    /// <summary>UC2 — records usage against a specific subscription's metered component.</summary>
    Task<UsageResult> RecordUsageAsync(int subscriptionId, int quantity, string? memo, CancellationToken cancellationToken = default);

    /// <summary>
    /// UC2 (automatic hook) — records usage against the user's active subscription, resolving it from
    /// <paramref name="userReference"/>. Returns null (does not throw) when the user has no active
    /// subscription, so best-effort callers such as the order-placed hook never break the order flow.
    /// </summary>
    Task<UsageResult?> RecordUsageForUserAsync(string userReference, int quantity, string? memo, CancellationToken cancellationToken = default);

    /// <summary>UC3 step 2 — previews the cost of a plan change without committing.</summary>
    Task<PlanChangePreview> PreviewPlanChangeAsync(int subscriptionId, string targetPlanHandle, bool immediate, CancellationToken cancellationToken = default);

    /// <summary>
    /// UC3 step 4 — commits a plan change. <paramref name="expectedPreviewToken"/> must match a freshly
    /// recomputed preview or the commit is rejected as stale. Publishes <c>SubscriptionPlanChanged</c>.
    /// </summary>
    Task<CustomerSubscription> ChangePlanAsync(int subscriptionId, string targetPlanHandle, bool immediate, string expectedPreviewToken, CancellationToken cancellationToken = default);

    /// <summary>UC4 — pause. Publishes <c>SubscriptionStateChanged</c>.</summary>
    Task<CustomerSubscription> PauseAsync(int subscriptionId, CancellationToken cancellationToken = default);

    /// <summary>UC4 — resume. Publishes <c>SubscriptionStateChanged</c>.</summary>
    Task<CustomerSubscription> ResumeAsync(int subscriptionId, CancellationToken cancellationToken = default);

    /// <summary>UC4 — cancel immediately or at end-of-period. Publishes <c>SubscriptionStateChanged</c>.</summary>
    Task<CustomerSubscription> CancelAsync(int subscriptionId, bool immediate, string? reason, CancellationToken cancellationToken = default);

    /// <summary>UC4 — reactivate a canceled subscription. Publishes <c>SubscriptionStateChanged</c>.</summary>
    Task<CustomerSubscription> ReactivateAsync(int subscriptionId, CancellationToken cancellationToken = default);
}
