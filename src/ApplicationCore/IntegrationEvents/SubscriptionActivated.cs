using System;
using MediatR;

namespace Microsoft.eShopWeb.ApplicationCore.IntegrationEvents;

/// <summary>
/// Published in-process (best-effort, MediatR — plan §2.5) after a subscription is successfully
/// activated in the billing provider (UC1 step 6). In-process handlers may send a confirmation
/// email or write an audit log; a handler failure never rolls back the enrollment.
/// </summary>
public class SubscriptionActivated : INotification
{
    public SubscriptionActivated(string userReference, int subscriptionId, string planHandle,
        string planName, decimal price, string currency, string state, DateTimeOffset? nextBillingDate)
    {
        UserReference = userReference;
        SubscriptionId = subscriptionId;
        PlanHandle = planHandle;
        PlanName = planName;
        Price = price;
        Currency = currency;
        State = state;
        NextBillingDate = nextBillingDate;
    }

    public string UserReference { get; }
    public int SubscriptionId { get; }
    public string PlanHandle { get; }
    public string PlanName { get; }
    public decimal Price { get; }
    public string Currency { get; }
    public string State { get; }
    public DateTimeOffset? NextBillingDate { get; }
}
