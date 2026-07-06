using System;
using MediatR;

namespace Microsoft.eShopWeb.ApplicationCore.IntegrationEvents;

/// <summary>
/// Published in-process (best-effort — plan §2.5) after a subscription's plan is changed (UC3 step 5).
/// </summary>
public class SubscriptionPlanChanged : INotification
{
    public SubscriptionPlanChanged(string userReference, int subscriptionId, string oldPlanHandle,
        string newPlanHandle, decimal prorationAmount, bool immediate, DateTimeOffset? effectiveDate)
    {
        UserReference = userReference;
        SubscriptionId = subscriptionId;
        OldPlanHandle = oldPlanHandle;
        NewPlanHandle = newPlanHandle;
        ProrationAmount = prorationAmount;
        Immediate = immediate;
        EffectiveDate = effectiveDate;
    }

    public string UserReference { get; }
    public int SubscriptionId { get; }
    public string OldPlanHandle { get; }
    public string NewPlanHandle { get; }
    public decimal ProrationAmount { get; }
    public bool Immediate { get; }
    public DateTimeOffset? EffectiveDate { get; }
}
