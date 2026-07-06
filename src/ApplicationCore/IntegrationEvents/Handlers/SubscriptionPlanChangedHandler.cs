using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;

namespace Microsoft.eShopWeb.ApplicationCore.IntegrationEvents.Handlers;

/// <summary>In-process audit reaction to <see cref="SubscriptionPlanChanged"/> (plan §2.5).</summary>
public class SubscriptionPlanChangedHandler : INotificationHandler<SubscriptionPlanChanged>
{
    private readonly IAppLogger<SubscriptionPlanChangedHandler> _logger;

    public SubscriptionPlanChangedHandler(IAppLogger<SubscriptionPlanChangedHandler> logger)
    {
        _logger = logger;
    }

    public Task Handle(SubscriptionPlanChanged notification, CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Subscription plan changed: subscription {SubscriptionId} {OldPlan} -> {NewPlan} " +
            "(proration {Proration:C}, {Timing}).",
            notification.SubscriptionId, notification.OldPlanHandle, notification.NewPlanHandle,
            notification.ProrationAmount, notification.Immediate ? "immediate" : "at renewal");

        return Task.CompletedTask;
    }
}
