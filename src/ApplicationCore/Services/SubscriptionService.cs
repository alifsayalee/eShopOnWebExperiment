using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Ardalis.GuardClauses;
using MediatR;
using Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate;
using Microsoft.eShopWeb.ApplicationCore.Exceptions;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.ApplicationCore.IntegrationEvents;

namespace Microsoft.eShopWeb.ApplicationCore.Services;

/// <summary>
/// Orchestrates the subscription use cases (mirrors <see cref="OrderService"/>): validates input,
/// drives the provider-agnostic <see cref="IBillingClient"/>, and publishes MediatR notifications on
/// state changes. Domain validation runs before any provider call; provider/transport failures surface
/// as <see cref="BillingProviderException"/> and never roll back on a failed notification (plan §2.5).
/// </summary>
public class SubscriptionService : ISubscriptionService
{
    private readonly IBillingClient _billingClient;
    private readonly IPublisher _publisher;
    private readonly IAppLogger<SubscriptionService> _logger;

    public SubscriptionService(IBillingClient billingClient, IPublisher publisher,
        IAppLogger<SubscriptionService> logger)
    {
        _billingClient = billingClient;
        _publisher = publisher;
        _logger = logger;
    }

    public Task<IReadOnlyList<SubscriptionPlan>> ListPlansAsync(CancellationToken cancellationToken = default) =>
        _billingClient.ListPlansAsync(cancellationToken);

    public async Task<CustomerSubscription> SubscribeAsync(string userReference, string email,
        string planHandle, CancellationToken cancellationToken = default)
    {
        Guard.Against.NullOrWhiteSpace(userReference, nameof(userReference));
        Guard.Against.NullOrWhiteSpace(planHandle, nameof(planHandle));

        // Fail early with a configuration error rather than enrolling against a guessed plan (UC1).
        var plan = await _billingClient.GetPlanAsync(planHandle, cancellationToken);
        if (plan is null)
        {
            throw new BillingConfigurationException(
                $"The configured plan handle '{planHandle}' does not resolve in the billing provider. " +
                "Verify the sandbox seed (plan UC0) and the configured product handles.");
        }

        // Idempotent duplicate-subscribe guard: never create a second active enrollment (UC1).
        var existing = await _billingClient.GetActiveSubscriptionAsync(userReference, cancellationToken);
        if (existing is not null)
        {
            _logger.LogInformation("User {UserReference} already has active subscription {SubscriptionId}; returning it.",
                userReference, existing.Id);
            return existing;
        }

        var customerId = await _billingClient.EnsureCustomerAsync(userReference, email, cancellationToken);
        var subscription = await _billingClient.CreateSubscriptionAsync(customerId, planHandle, cancellationToken);

        await PublishSafeAsync(new SubscriptionActivated(userReference, subscription.Id, subscription.ProductHandle,
            subscription.ProductName, subscription.Price, subscription.Currency, subscription.State,
            subscription.CurrentPeriodEndsAt), cancellationToken);

        return subscription;
    }

    public Task<IReadOnlyList<CustomerSubscription>> GetMySubscriptionsAsync(string userReference,
        CancellationToken cancellationToken = default)
    {
        Guard.Against.NullOrWhiteSpace(userReference, nameof(userReference));
        return _billingClient.ListSubscriptionsAsync(userReference, cancellationToken);
    }

    public Task<CustomerSubscription> GetSubscriptionAsync(int subscriptionId,
        CancellationToken cancellationToken = default) =>
        _billingClient.GetSubscriptionAsync(subscriptionId, cancellationToken);

    public Task<MeteredComponentInfo> GetMeteredComponentAsync(CancellationToken cancellationToken = default) =>
        _billingClient.GetMeteredComponentAsync(cancellationToken);

    public async Task<UsageResult> RecordUsageAsync(int subscriptionId, int quantity, string? memo,
        CancellationToken cancellationToken = default)
    {
        // Reject invalid input before any provider call (UC2).
        if (quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), quantity,
                "Usage quantity must be a positive whole number.");
        }

        // Validate the configured component is of metered kind before recording (UC2 precondition).
        var component = await _billingClient.GetMeteredComponentAsync(cancellationToken);
        if (!component.IsMetered)
        {
            throw new BillingConfigurationException(
                $"The configured usage component '{component.Handle}' is not of metered kind (kind '{component.Kind}'). " +
                "Recreate it as Metered (plan UC0) before recording usage.");
        }

        // The subscription must be active to accrue usage (UC2 failure scenarios).
        var subscription = await _billingClient.GetSubscriptionAsync(subscriptionId, cancellationToken);
        if (!subscription.IsActive)
        {
            throw new InvalidOperationException(
                $"Subscription {subscriptionId} is '{subscription.State}', not active; usage cannot be recorded.");
        }

        return await _billingClient.RecordUsageAsync(subscriptionId, quantity, memo, cancellationToken);
    }

    public async Task<UsageResult?> RecordUsageForUserAsync(string userReference, int quantity, string? memo,
        CancellationToken cancellationToken = default)
    {
        Guard.Against.NullOrWhiteSpace(userReference, nameof(userReference));
        if (quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), quantity,
                "Usage quantity must be a positive whole number.");
        }

        var subscription = await _billingClient.GetActiveSubscriptionAsync(userReference, cancellationToken);
        if (subscription is null)
        {
            // Best-effort hook: the user simply has no active subscription to bill against.
            return null;
        }

        return await RecordUsageAsync(subscription.Id, quantity, memo, cancellationToken);
    }

    public async Task<PlanChangePreview> PreviewPlanChangeAsync(int subscriptionId, string targetPlanHandle,
        bool immediate, CancellationToken cancellationToken = default)
    {
        Guard.Against.NullOrWhiteSpace(targetPlanHandle, nameof(targetPlanHandle));

        var subscription = await _billingClient.GetSubscriptionAsync(subscriptionId, cancellationToken);
        ValidatePlanChangeIsPossible(subscription, targetPlanHandle);

        var targetPlan = await _billingClient.GetPlanAsync(targetPlanHandle, cancellationToken);
        if (targetPlan is null)
        {
            throw new BillingConfigurationException(
                $"The target plan handle '{targetPlanHandle}' does not resolve in the billing provider (plan UC0).");
        }

        return await _billingClient.PreviewPlanChangeAsync(subscriptionId, targetPlanHandle, immediate, cancellationToken);
    }

    public async Task<CustomerSubscription> ChangePlanAsync(int subscriptionId, string targetPlanHandle,
        bool immediate, string expectedPreviewToken, CancellationToken cancellationToken = default)
    {
        Guard.Against.NullOrWhiteSpace(targetPlanHandle, nameof(targetPlanHandle));
        Guard.Against.NullOrWhiteSpace(expectedPreviewToken, nameof(expectedPreviewToken));

        var subscription = await _billingClient.GetSubscriptionAsync(subscriptionId, cancellationToken);
        ValidatePlanChangeIsPossible(subscription, targetPlanHandle);

        var targetPlan = await _billingClient.GetPlanAsync(targetPlanHandle, cancellationToken);
        if (targetPlan is null)
        {
            throw new BillingConfigurationException(
                $"The target plan handle '{targetPlanHandle}' does not resolve in the billing provider (plan UC0).");
        }

        // Reject a stale preview: recompute the preview and require the confirmed basis to still match,
        // so we never silently apply a different amount than the one shown (UC3 / §6 Phase 4).
        var freshPreview = await _billingClient.PreviewPlanChangeAsync(subscriptionId, targetPlanHandle, immediate, cancellationToken);
        if (!string.Equals(freshPreview.Token, expectedPreviewToken, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "The plan-change preview is stale — the price or proration basis changed since it was shown. " +
                "Please review a fresh preview before confirming.");
        }

        var oldPlanHandle = subscription.ProductHandle;
        var updated = await _billingClient.ChangePlanAsync(subscriptionId, targetPlanHandle, immediate, cancellationToken);

        await PublishSafeAsync(new SubscriptionPlanChanged(updated.CustomerReference, updated.Id, oldPlanHandle,
            updated.ProductHandle, freshPreview.ProrationAmount, immediate, freshPreview.EffectiveDate), cancellationToken);

        return updated;
    }

    public Task<CustomerSubscription> PauseAsync(int subscriptionId, CancellationToken cancellationToken = default) =>
        TransitionAsync(subscriptionId, "pause",
            canApply: s => s.IsActive,
            rejection: s => $"Cannot pause subscription {subscriptionId} in state '{s.State}'. Only an active subscription can be paused.",
            apply: (id, ct) => _billingClient.PauseAsync(id, ct),
            cancellationToken);

    public Task<CustomerSubscription> ResumeAsync(int subscriptionId, CancellationToken cancellationToken = default) =>
        TransitionAsync(subscriptionId, "resume",
            canApply: s => string.Equals(s.State, SubscriptionState.Paused, StringComparison.OrdinalIgnoreCase),
            rejection: s => $"Cannot resume subscription {subscriptionId} in state '{s.State}'. Only a paused subscription can be resumed.",
            apply: (id, ct) => _billingClient.ResumeAsync(id, ct),
            cancellationToken);

    public Task<CustomerSubscription> CancelAsync(int subscriptionId, bool immediate, string? reason,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(subscriptionId, immediate ? "cancel" : "cancel at end of period",
            canApply: s => SubscriptionState.IsLive(s.State),
            rejection: s => $"Cannot cancel subscription {subscriptionId} in state '{s.State}'. It is not in a live state.",
            apply: (id, ct) => _billingClient.CancelAsync(id, immediate, reason, ct),
            cancellationToken);

    public Task<CustomerSubscription> ReactivateAsync(int subscriptionId, CancellationToken cancellationToken = default) =>
        TransitionAsync(subscriptionId, "reactivate",
            canApply: s => string.Equals(s.State, SubscriptionState.Canceled, StringComparison.OrdinalIgnoreCase),
            rejection: s => $"Cannot reactivate subscription {subscriptionId} in state '{s.State}'. Only a canceled subscription can be reactivated.",
            apply: (id, ct) => _billingClient.ReactivateAsync(id, ct),
            cancellationToken);

    /// <summary>
    /// Shared lifecycle driver (UC4): read current state, reject illegal transitions before any provider
    /// call, apply the transition, then publish <c>SubscriptionStateChanged</c> best-effort.
    /// </summary>
    private async Task<CustomerSubscription> TransitionAsync(int subscriptionId, string action,
        Func<CustomerSubscription, bool> canApply, Func<CustomerSubscription, string> rejection,
        Func<int, CancellationToken, Task<CustomerSubscription>> apply, CancellationToken cancellationToken)
    {
        var current = await _billingClient.GetSubscriptionAsync(subscriptionId, cancellationToken);
        if (!canApply(current))
        {
            throw new InvalidOperationException(rejection(current));
        }

        var updated = await apply(subscriptionId, cancellationToken);

        var effectiveDate = updated.CancelAtEndOfPeriod
            ? updated.CurrentPeriodEndsAt
            : updated.CanceledAt ?? DateTimeOffset.UtcNow;

        await PublishSafeAsync(new SubscriptionStateChanged(updated.CustomerReference, updated.Id,
            current.State, updated.State, effectiveDate), cancellationToken);

        _logger.LogInformation("Subscription {SubscriptionId} {Action}: {OldState} -> {NewState}.",
            subscriptionId, action, current.State, updated.State);

        return updated;
    }

    private static void ValidatePlanChangeIsPossible(CustomerSubscription subscription, string targetPlanHandle)
    {
        if (!SubscriptionState.IsLive(subscription.State))
        {
            throw new InvalidOperationException(
                $"Subscription {subscription.Id} is '{subscription.State}' and cannot change plan. Reactivate it first (UC4).");
        }

        if (string.Equals(subscription.ProductHandle, targetPlanHandle, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Subscription {subscription.Id} is already on plan '{targetPlanHandle}'. Nothing to change.");
        }
    }

    /// <summary>
    /// Publishes a notification best-effort: a handler failure is logged and swallowed so the provider
    /// action that already succeeded is never rolled back (plan §2.5).
    /// </summary>
    private async Task PublishSafeAsync(INotification notification, CancellationToken cancellationToken)
    {
        try
        {
            await _publisher.Publish(notification, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("In-process notification {Notification} failed after a successful billing action: {Error}",
                notification.GetType().Name, ex.Message);
        }
    }
}
