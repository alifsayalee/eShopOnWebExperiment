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
/// UC1 — the storefront Plans page. Lists the available subscription plans and lets the signed-in
/// customer subscribe. Mirrors the Basket page pattern (cookie auth, in-process service call).
/// </summary>
[Authorize]
public class PlansModel : PageModel
{
    private readonly ISubscriptionService _subscriptionService;
    private readonly IAppLogger<PlansModel> _logger;

    public PlansModel(ISubscriptionService subscriptionService, IAppLogger<PlansModel> logger)
    {
        _subscriptionService = subscriptionService;
        _logger = logger;
    }

    public IReadOnlyList<SubscriptionPlan> Plans { get; private set; } = Array.Empty<SubscriptionPlan>();

    /// <summary>The plan the customer is already actively subscribed to, if any (to mark "current").</summary>
    public string? ActivePlanHandle { get; private set; }

    [TempData]
    public string? StatusMessage { get; set; }

    public string? ErrorMessage { get; private set; }

    public async Task OnGetAsync()
    {
        await LoadAsync();
    }

    public async Task<IActionResult> OnPostAsync(string planHandle)
    {
        var userName = User.Identity?.Name;
        Guard.Against.NullOrEmpty(userName, nameof(userName));

        if (string.IsNullOrWhiteSpace(planHandle))
        {
            ErrorMessage = "Please choose a plan to subscribe to.";
            await LoadAsync();
            return Page();
        }

        try
        {
            var subscription = await _subscriptionService.SubscribeAsync(userName, userName, planHandle);
            StatusMessage = $"You are subscribed to {subscription.ProductName} ({subscription.State}).";
            return RedirectToPage("Mine");
        }
        catch (Exception ex) when (ex is BillingProviderException or BillingConfigurationException
                                       or InvalidOperationException or ArgumentException)
        {
            _logger.LogWarning("Subscribe failed for {User} to {Plan}: {Error}", userName, planHandle, ex.Message);
            ErrorMessage = ex.Message;
            await LoadAsync();
            return Page();
        }
    }

    private async Task LoadAsync()
    {
        try
        {
            Plans = await _subscriptionService.ListPlansAsync();

            var userName = User.Identity?.Name;
            if (!string.IsNullOrEmpty(userName))
            {
                var subscriptions = await _subscriptionService.GetMySubscriptionsAsync(userName);
                foreach (var subscription in subscriptions)
                {
                    if (subscription.IsActive)
                    {
                        ActivePlanHandle = subscription.ProductHandle;
                        break;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is BillingProviderException or BillingConfigurationException)
        {
            _logger.LogWarning("Listing plans failed: {Error}", ex.Message);
            ErrorMessage = "Subscription plans are temporarily unavailable. Please try again shortly.";
        }
    }
}
