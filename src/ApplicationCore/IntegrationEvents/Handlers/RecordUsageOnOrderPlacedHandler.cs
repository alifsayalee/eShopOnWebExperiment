using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;

namespace Microsoft.eShopWeb.ApplicationCore.IntegrationEvents.Handlers;

/// <summary>
/// UC2 automatic usage hook (§8): "one order placed → one billable unit". Records a single unit of
/// metered usage against the buyer's active subscription. Entirely best-effort — if the buyer has no
/// active subscription, or the provider call fails, it logs and returns without disturbing the order
/// lifecycle (plan §2.5, UC2 failure scenarios).
/// </summary>
public class RecordUsageOnOrderPlacedHandler : INotificationHandler<OrderPlaced>
{
    private readonly ISubscriptionService _subscriptionService;
    private readonly IAppLogger<RecordUsageOnOrderPlacedHandler> _logger;

    public RecordUsageOnOrderPlacedHandler(ISubscriptionService subscriptionService,
        IAppLogger<RecordUsageOnOrderPlacedHandler> logger)
    {
        _subscriptionService = subscriptionService;
        _logger = logger;
    }

    public async Task Handle(OrderPlaced notification, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _subscriptionService.RecordUsageForUserAsync(
                notification.BuyerId, quantity: 1, memo: $"eShopOnWeb order #{notification.OrderId}", cancellationToken);

            if (result is null)
            {
                _logger.LogInformation(
                    "Order #{OrderId} placed by {BuyerId}: no active subscription, no usage recorded.",
                    notification.OrderId, notification.BuyerId);
            }
            else
            {
                var total = result.PeriodToDateTotal?.ToString() ?? "unavailable";
                _logger.LogInformation(
                    "Order #{OrderId} placed by {BuyerId}: recorded 1 usage unit (period-to-date {Total}).",
                    notification.OrderId, notification.BuyerId, total);
            }
        }
        catch (Exception ex)
        {
            // Never let a billing side-effect break the order flow.
            _logger.LogWarning("Automatic usage recording for order #{OrderId} failed: {Error}",
                notification.OrderId, ex.Message);
        }
    }
}
