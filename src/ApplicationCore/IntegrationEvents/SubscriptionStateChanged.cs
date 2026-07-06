using System;
using MediatR;

namespace Microsoft.eShopWeb.ApplicationCore.IntegrationEvents;

/// <summary>
/// Published in-process (best-effort — plan §2.5) after a subscription lifecycle transition
/// (pause / resume / cancel / reactivate — UC4 step 3), carrying old → new state.
/// </summary>
public class SubscriptionStateChanged : INotification
{
    public SubscriptionStateChanged(string userReference, int subscriptionId, string oldState,
        string newState, DateTimeOffset? effectiveDate)
    {
        UserReference = userReference;
        SubscriptionId = subscriptionId;
        OldState = oldState;
        NewState = newState;
        EffectiveDate = effectiveDate;
    }

    public string UserReference { get; }
    public int SubscriptionId { get; }
    public string OldState { get; }
    public string NewState { get; }
    public DateTimeOffset? EffectiveDate { get; }
}
