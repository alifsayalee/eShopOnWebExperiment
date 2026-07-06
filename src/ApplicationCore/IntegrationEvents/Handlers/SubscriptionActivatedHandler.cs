using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;

namespace Microsoft.eShopWeb.ApplicationCore.IntegrationEvents.Handlers;

/// <summary>
/// In-process reaction to <see cref="SubscriptionActivated"/> (plan §2.5): writes an audit log line
/// and sends a best-effort confirmation email via the existing <see cref="IEmailSender"/>.
/// </summary>
public class SubscriptionActivatedHandler : INotificationHandler<SubscriptionActivated>
{
    private readonly IEmailSender _emailSender;
    private readonly IAppLogger<SubscriptionActivatedHandler> _logger;

    public SubscriptionActivatedHandler(IEmailSender emailSender, IAppLogger<SubscriptionActivatedHandler> logger)
    {
        _emailSender = emailSender;
        _logger = logger;
    }

    public async Task Handle(SubscriptionActivated notification, CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Subscription activated: user {UserReference} subscription {SubscriptionId} plan {PlanHandle} ({State}).",
            notification.UserReference, notification.SubscriptionId, notification.PlanHandle, notification.State);

        var nextBilling = notification.NextBillingDate.HasValue
            ? notification.NextBillingDate.Value.ToString("d")
            : "n/a";

        await _emailSender.SendEmailAsync(notification.UserReference, "Your eShopOnWeb subscription is active",
            $"You are subscribed to {notification.PlanName} at {notification.Price:C} / billing period. " +
            $"Next billing date: {nextBilling}.");
    }
}
