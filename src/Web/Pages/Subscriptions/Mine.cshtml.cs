using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Ardalis.GuardClauses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate;
using Microsoft.eShopWeb.ApplicationCore.Exceptions;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;

namespace Microsoft.eShopWeb.Web.Pages.Subscriptions;

/// <summary>
/// The storefront subscription management surface for the signed-in customer: view subscriptions (UC1),
/// record usage (UC2), preview + commit a plan change (UC3), and pause/resume/cancel/reactivate (UC4).
/// Every action re-verifies that the target subscription belongs to the caller (defense against IDOR).
/// </summary>
[Authorize]
public class MineModel : PageModel
{
    private readonly ISubscriptionService _subscriptionService;
    private readonly IAppLogger<MineModel> _logger;

    public MineModel(ISubscriptionService subscriptionService, IAppLogger<MineModel> logger)
    {
        _subscriptionService = subscriptionService;
        _logger = logger;
    }

    public IReadOnlyList<CustomerSubscription> Subscriptions { get; private set; } = Array.Empty<CustomerSubscription>();
    public IReadOnlyList<SubscriptionPlan> Plans { get; private set; } = Array.Empty<SubscriptionPlan>();
    public MeteredComponentInfo? MeteredComponent { get; private set; }

    /// <summary>Set after a plan-change preview so the page can render a confirm step.</summary>
    public PlanChangePreview? Preview { get; private set; }

    [TempData]
    public string? StatusMessage { get; set; }

    public string? ErrorMessage { get; private set; }

    public async Task OnGetAsync()
    {
        await LoadAsync();
    }

    public async Task<IActionResult> OnPostRecordUsageAsync(int subscriptionId, int quantity, string? memo)
    {
        return await GuardedAsync(subscriptionId, async () =>
        {
            var result = await _subscriptionService.RecordUsageAsync(subscriptionId, quantity, memo);
            var total = result.PeriodToDateTotal.HasValue ? result.PeriodToDateTotal.Value.ToString() : "unavailable";
            StatusMessage = $"Recorded {result.QuantityRecorded} unit(s) of {result.ComponentHandle}. " +
                            $"Period-to-date total: {total}. It will appear on your next renewal invoice.";
            return RedirectToPage();
        });
    }

    public async Task<IActionResult> OnPostPreviewAsync(int subscriptionId, string targetPlanHandle, bool immediate)
    {
        var ownership = await EnsureOwnedAsync(subscriptionId);
        if (ownership is not null)
        {
            return ownership;
        }

        try
        {
            Preview = await _subscriptionService.PreviewPlanChangeAsync(subscriptionId, targetPlanHandle, immediate);
        }
        catch (Exception ex) when (IsHandled(ex))
        {
            ErrorMessage = ex.Message;
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostChangePlanAsync(int subscriptionId, string targetPlanHandle,
        bool immediate, string previewToken)
    {
        return await GuardedAsync(subscriptionId, async () =>
        {
            var updated = await _subscriptionService.ChangePlanAsync(subscriptionId, targetPlanHandle, immediate, previewToken);
            StatusMessage = $"Plan changed to {updated.ProductName} ({(immediate ? "effective now" : "effective next renewal")}).";
            return RedirectToPage();
        });
    }

    public async Task<IActionResult> OnPostLifecycleAsync(int subscriptionId, string action, bool immediate, string? reason)
    {
        return await GuardedAsync(subscriptionId, async () =>
        {
            var normalized = action?.Trim().ToLowerInvariant();
            CustomerSubscription updated = normalized switch
            {
                "pause" => await _subscriptionService.PauseAsync(subscriptionId),
                "resume" => await _subscriptionService.ResumeAsync(subscriptionId),
                "cancel" => await _subscriptionService.CancelAsync(subscriptionId, immediate, reason),
                "reactivate" => await _subscriptionService.ReactivateAsync(subscriptionId),
                _ => throw new ArgumentException($"Unknown lifecycle action '{action}'.", nameof(action)),
            };

            StatusMessage = $"Subscription is now '{updated.State}'.";
            return RedirectToPage();
        });
    }

    /// <summary>Runs an action after verifying ownership, mapping handled errors to an on-page message.</summary>
    private async Task<IActionResult> GuardedAsync(int subscriptionId, Func<Task<IActionResult>> action)
    {
        var ownership = await EnsureOwnedAsync(subscriptionId);
        if (ownership is not null)
        {
            return ownership;
        }

        try
        {
            return await action();
        }
        catch (Exception ex) when (IsHandled(ex))
        {
            _logger.LogWarning("Subscription action failed for {SubscriptionId}: {Error}", subscriptionId, ex.Message);
            ErrorMessage = ex.Message;
            await LoadAsync();
            return Page();
        }
    }

    /// <summary>
    /// Verifies the current user owns <paramref name="subscriptionId"/>. Returns null when owned, or an
    /// IActionResult (the reloaded page with an error) when not — never acts on another user's subscription.
    /// </summary>
    private async Task<IActionResult?> EnsureOwnedAsync(int subscriptionId)
    {
        var userName = User.Identity?.Name;
        Guard.Against.NullOrEmpty(userName, nameof(userName));

        try
        {
            var subscription = await _subscriptionService.GetSubscriptionAsync(subscriptionId);
            if (!string.Equals(subscription.CustomerReference, userName, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("User {User} attempted to manage subscription {SubscriptionId} they do not own.",
                    userName, subscriptionId);
                ErrorMessage = "That subscription was not found on your account.";
                await LoadAsync();
                return Page();
            }
        }
        catch (Exception ex) when (IsHandled(ex))
        {
            ErrorMessage = ex.Message;
            await LoadAsync();
            return Page();
        }

        return null;
    }

    private async Task LoadAsync()
    {
        var userName = User.Identity?.Name;
        Guard.Against.NullOrEmpty(userName, nameof(userName));

        try
        {
            Subscriptions = await _subscriptionService.GetMySubscriptionsAsync(userName);
            Plans = await _subscriptionService.ListPlansAsync();
        }
        catch (Exception ex) when (ex is BillingProviderException or BillingConfigurationException)
        {
            _logger.LogWarning("Loading subscriptions failed: {Error}", ex.Message);
            ErrorMessage ??= "Your subscriptions are temporarily unavailable. Please try again shortly.";
        }

        // Best-effort: the metered-component label enriches the usage panel but is not essential.
        try
        {
            MeteredComponent = await _subscriptionService.GetMeteredComponentAsync();
        }
        catch (Exception ex) when (ex is BillingProviderException or BillingConfigurationException)
        {
            _logger.LogWarning("Loading metered component failed: {Error}", ex.Message);
        }
    }

    private static bool IsHandled(Exception ex) =>
        ex is BillingProviderException or BillingConfigurationException or InvalidOperationException or ArgumentException;
}
