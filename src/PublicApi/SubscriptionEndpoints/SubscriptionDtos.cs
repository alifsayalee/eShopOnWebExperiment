using System;
using Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate;

namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

/// <summary>API-facing view of a subscribable plan (UC1).</summary>
public class SubscriptionPlanDto
{
    public string Handle { get; set; } = string.Empty;
    public int ProductId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public string Currency { get; set; } = "USD";
    public int Interval { get; set; }
    public string IntervalUnit { get; set; } = string.Empty;
    public string BillingIntervalLabel { get; set; } = string.Empty;
    public bool RequiresPaymentMethod { get; set; }
}

/// <summary>API-facing view of a customer's subscription state (UC1/UC4).</summary>
public class CustomerSubscriptionDto
{
    public int Id { get; set; }
    public string State { get; set; } = string.Empty;
    public string ProductHandle { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTimeOffset? CurrentPeriodEndsAt { get; set; }
    public bool CancelAtEndOfPeriod { get; set; }
    public bool IsActive { get; set; }
}

/// <summary>API-facing view of a usage record result (UC2).</summary>
public class UsageResultDto
{
    public int QuantityRecorded { get; set; }
    public string ComponentHandle { get; set; } = string.Empty;
    public int? PeriodToDateTotal { get; set; }
    public string? Memo { get; set; }
}

/// <summary>API-facing view of a plan-change preview (UC3).</summary>
public class PlanChangePreviewDto
{
    public int SubscriptionId { get; set; }
    public string CurrentPlanHandle { get; set; } = string.Empty;
    public string TargetPlanHandle { get; set; } = string.Empty;
    public bool Immediate { get; set; }
    public decimal ProrationAmount { get; set; }
    public decimal NewPlanPrice { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTimeOffset? EffectiveDate { get; set; }
    public string Token { get; set; } = string.Empty;
}

/// <summary>Maps ApplicationCore subscription read-models to the API DTOs.</summary>
public static class SubscriptionDtoMapper
{
    public static SubscriptionPlanDto ToDto(this SubscriptionPlan plan) => new()
    {
        Handle = plan.Handle,
        ProductId = plan.ProductId,
        Name = plan.Name,
        Description = plan.Description,
        Price = plan.Price,
        Currency = plan.Currency,
        Interval = plan.Interval,
        IntervalUnit = plan.IntervalUnit,
        BillingIntervalLabel = plan.BillingIntervalLabel,
        RequiresPaymentMethod = plan.RequiresPaymentMethod,
    };

    public static CustomerSubscriptionDto ToDto(this CustomerSubscription subscription) => new()
    {
        Id = subscription.Id,
        State = subscription.State,
        ProductHandle = subscription.ProductHandle,
        ProductName = subscription.ProductName,
        Price = subscription.Price,
        Currency = subscription.Currency,
        CurrentPeriodEndsAt = subscription.CurrentPeriodEndsAt,
        CancelAtEndOfPeriod = subscription.CancelAtEndOfPeriod,
        IsActive = subscription.IsActive,
    };

    public static UsageResultDto ToDto(this UsageResult usage) => new()
    {
        QuantityRecorded = usage.QuantityRecorded,
        ComponentHandle = usage.ComponentHandle,
        PeriodToDateTotal = usage.PeriodToDateTotal,
        Memo = usage.Memo,
    };

    public static PlanChangePreviewDto ToDto(this PlanChangePreview preview) => new()
    {
        SubscriptionId = preview.SubscriptionId,
        CurrentPlanHandle = preview.CurrentPlanHandle,
        TargetPlanHandle = preview.TargetPlanHandle,
        Immediate = preview.Immediate,
        ProrationAmount = preview.ProrationAmount,
        NewPlanPrice = preview.NewPlanPrice,
        Currency = preview.Currency,
        EffectiveDate = preview.EffectiveDate,
        Token = preview.Token,
    };
}
