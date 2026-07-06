using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate;

namespace Microsoft.eShopWeb.ApplicationCore.Interfaces;

/// <summary>
/// The single, provider-agnostic seam to the billing provider (plan §2.2). Exactly one concrete
/// implementation exists — <c>MaxioBillingClient</c> in Infrastructure — and nothing else in the
/// application talks to the provider directly. All methods return normalized domain read-models and
/// throw <see cref="Exceptions.BillingProviderException"/> / <see cref="Exceptions.BillingConfigurationException"/>
/// so callers never see provider SDK types.
/// </summary>
public interface IBillingClient
{
    /// <summary>Lists the subscribable plans in the configured product family (UC1 step 1).</summary>
    Task<IReadOnlyList<SubscriptionPlan>> ListPlansAsync(CancellationToken cancellationToken = default);

    /// <summary>Resolves a single plan by its configured handle, or null if it does not resolve.</summary>
    Task<SubscriptionPlan?> GetPlanAsync(string productHandle, CancellationToken cancellationToken = default);

    /// <summary>Reads the configured metered component and whether it is of metered kind (UC2 validation).</summary>
    Task<MeteredComponentInfo> GetMeteredComponentAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Ensures a provider customer exists for the eShopOnWeb user, keyed idempotently on
    /// <paramref name="userReference"/> (email/username). Returns the provider customer id.
    /// </summary>
    Task<int> EnsureCustomerAsync(string userReference, string email, CancellationToken cancellationToken = default);

    /// <summary>All subscriptions belonging to the eShopOnWeb user (empty if the customer is unknown).</summary>
    Task<IReadOnlyList<CustomerSubscription>> ListSubscriptionsAsync(string userReference, CancellationToken cancellationToken = default);

    /// <summary>The user's current active subscription in the configured family, or null if none.</summary>
    Task<CustomerSubscription?> GetActiveSubscriptionAsync(string userReference, CancellationToken cancellationToken = default);

    /// <summary>Reads a single subscription's current state from the provider (the system of record).</summary>
    Task<CustomerSubscription> GetSubscriptionAsync(int subscriptionId, CancellationToken cancellationToken = default);

    /// <summary>Enrolls an existing provider customer in the given plan (UC1 step 4).</summary>
    Task<CustomerSubscription> CreateSubscriptionAsync(int customerId, string productHandle, CancellationToken cancellationToken = default);

    /// <summary>Records metered usage against the configured component on a subscription (UC2 step 2).</summary>
    Task<UsageResult> RecordUsageAsync(int subscriptionId, int quantity, string? memo, CancellationToken cancellationToken = default);

    /// <summary>Reads the period-to-date usage total for the configured component, or null if unavailable.</summary>
    Task<int?> GetUsageTotalAsync(int subscriptionId, CancellationToken cancellationToken = default);

    /// <summary>Previews a plan change without committing (UC3 step 2).</summary>
    Task<PlanChangePreview> PreviewPlanChangeAsync(int subscriptionId, string targetProductHandle, bool immediate, CancellationToken cancellationToken = default);

    /// <summary>Commits a plan change with the chosen timing (UC3 step 4).</summary>
    Task<CustomerSubscription> ChangePlanAsync(int subscriptionId, string targetProductHandle, bool immediate, CancellationToken cancellationToken = default);

    /// <summary>Pauses (holds) an active subscription (UC4).</summary>
    Task<CustomerSubscription> PauseAsync(int subscriptionId, CancellationToken cancellationToken = default);

    /// <summary>Resumes a paused subscription (UC4).</summary>
    Task<CustomerSubscription> ResumeAsync(int subscriptionId, CancellationToken cancellationToken = default);

    /// <summary>Cancels a subscription immediately or at end-of-period (UC4).</summary>
    Task<CustomerSubscription> CancelAsync(int subscriptionId, bool immediate, string? reason, CancellationToken cancellationToken = default);

    /// <summary>Reactivates a canceled subscription (UC4).</summary>
    Task<CustomerSubscription> ReactivateAsync(int subscriptionId, CancellationToken cancellationToken = default);
}
