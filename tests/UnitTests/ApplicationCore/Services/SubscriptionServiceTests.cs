using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate;
using Microsoft.eShopWeb.ApplicationCore.Exceptions;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.ApplicationCore.IntegrationEvents;
using Microsoft.eShopWeb.ApplicationCore.Services;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Microsoft.eShopWeb.UnitTests.ApplicationCore.Services;

public class SubscriptionServiceTests
{
    private readonly IBillingClient _billingClient = Substitute.For<IBillingClient>();
    private readonly IPublisher _publisher = Substitute.For<IPublisher>();
    private readonly IAppLogger<SubscriptionService> _logger = Substitute.For<IAppLogger<SubscriptionService>>();
    private readonly SubscriptionService _service;

    private const string UserRef = "customer@example.com";
    private const string ProPlan = "eshop-pro";
    private const string BasicPlan = "basic-plan";

    public SubscriptionServiceTests()
    {
        _service = new SubscriptionService(_billingClient, _publisher, _logger);
    }

    private static SubscriptionPlan Plan(string handle) => new() { Handle = handle, ProductId = 1, Name = handle, Price = 10m };

    private static CustomerSubscription Sub(int id, string state, string handle = ProPlan) => new()
    {
        Id = id,
        CustomerReference = UserRef,
        State = state,
        ProductHandle = handle,
        ProductName = handle,
    };

    [Fact]
    public async Task Subscribe_WhenNoActiveSubscription_EnrollsAndPublishesActivated()
    {
        _billingClient.GetPlanAsync(ProPlan, Arg.Any<CancellationToken>()).Returns(Plan(ProPlan));
        _billingClient.GetActiveSubscriptionAsync(UserRef, Arg.Any<CancellationToken>()).Returns((CustomerSubscription?)null);
        _billingClient.EnsureCustomerAsync(UserRef, UserRef, Arg.Any<CancellationToken>()).Returns(42);
        _billingClient.CreateSubscriptionAsync(42, ProPlan, Arg.Any<CancellationToken>())
            .Returns(Sub(100, SubscriptionState.Active));

        var result = await _service.SubscribeAsync(UserRef, UserRef, ProPlan);

        Assert.Equal(100, result.Id);
        await _billingClient.Received(1).CreateSubscriptionAsync(42, ProPlan, Arg.Any<CancellationToken>());
        await _publisher.Received(1).Publish(Arg.Is<INotification>(n => n is SubscriptionActivated), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Subscribe_WhenActiveSubscriptionExists_ReturnsExistingWithoutEnrolling()
    {
        _billingClient.GetPlanAsync(ProPlan, Arg.Any<CancellationToken>()).Returns(Plan(ProPlan));
        _billingClient.GetActiveSubscriptionAsync(UserRef, Arg.Any<CancellationToken>())
            .Returns(Sub(7, SubscriptionState.Active));

        var result = await _service.SubscribeAsync(UserRef, UserRef, ProPlan);

        Assert.Equal(7, result.Id);
        await _billingClient.DidNotReceive().CreateSubscriptionAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _publisher.DidNotReceive().Publish(Arg.Any<INotification>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Subscribe_WhenPlanHandleDoesNotResolve_ThrowsConfigurationException()
    {
        _billingClient.GetPlanAsync("missing", Arg.Any<CancellationToken>()).Returns((SubscriptionPlan?)null);

        await Assert.ThrowsAsync<BillingConfigurationException>(() => _service.SubscribeAsync(UserRef, UserRef, "missing"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task RecordUsage_WithNonPositiveQuantity_Throws(int quantity)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _service.RecordUsageAsync(1, quantity, null));
        await _billingClient.DidNotReceive().RecordUsageAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordUsage_WhenComponentNotMetered_ThrowsConfigurationException()
    {
        _billingClient.GetMeteredComponentAsync(Arg.Any<CancellationToken>())
            .Returns(new MeteredComponentInfo { Handle = "api-call", Kind = "quantity_based_component", IsMetered = false });

        await Assert.ThrowsAsync<BillingConfigurationException>(() => _service.RecordUsageAsync(1, 5, null));
    }

    [Fact]
    public async Task RecordUsage_WhenSubscriptionInactive_ThrowsInvalidOperation()
    {
        _billingClient.GetMeteredComponentAsync(Arg.Any<CancellationToken>())
            .Returns(new MeteredComponentInfo { Handle = "api-call", Kind = "metered_component", IsMetered = true });
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>())
            .Returns(Sub(1, SubscriptionState.Canceled));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.RecordUsageAsync(1, 5, null));
    }

    [Fact]
    public async Task RecordUsageForUser_WhenNoActiveSubscription_ReturnsNull()
    {
        _billingClient.GetActiveSubscriptionAsync(UserRef, Arg.Any<CancellationToken>()).Returns((CustomerSubscription?)null);

        var result = await _service.RecordUsageForUserAsync(UserRef, 1, "order #1");

        Assert.Null(result);
    }

    [Fact]
    public async Task ChangePlan_WhenTargetSameAsCurrent_ThrowsInvalidOperation()
    {
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Sub(1, SubscriptionState.Active, ProPlan));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ChangePlanAsync(1, ProPlan, true, "token"));
    }

    [Fact]
    public async Task ChangePlan_WithStalePreviewToken_ThrowsAndDoesNotCommit()
    {
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Sub(1, SubscriptionState.Active, ProPlan));
        _billingClient.GetPlanAsync(BasicPlan, Arg.Any<CancellationToken>()).Returns(Plan(BasicPlan));
        _billingClient.PreviewPlanChangeAsync(1, BasicPlan, true, Arg.Any<CancellationToken>())
            .Returns(new PlanChangePreview { SubscriptionId = 1, Token = "fresh-token" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ChangePlanAsync(1, BasicPlan, true, "stale-token"));
        await _billingClient.DidNotReceive().ChangePlanAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePlan_WithMatchingToken_CommitsAndPublishes()
    {
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Sub(1, SubscriptionState.Active, ProPlan));
        _billingClient.GetPlanAsync(BasicPlan, Arg.Any<CancellationToken>()).Returns(Plan(BasicPlan));
        _billingClient.PreviewPlanChangeAsync(1, BasicPlan, true, Arg.Any<CancellationToken>())
            .Returns(new PlanChangePreview { SubscriptionId = 1, Token = "token-123" });
        _billingClient.ChangePlanAsync(1, BasicPlan, true, Arg.Any<CancellationToken>())
            .Returns(Sub(1, SubscriptionState.Active, BasicPlan));

        var result = await _service.ChangePlanAsync(1, BasicPlan, true, "token-123");

        Assert.Equal(BasicPlan, result.ProductHandle);
        await _publisher.Received(1).Publish(Arg.Is<INotification>(n => n is SubscriptionPlanChanged), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Pause_WhenNotActive_ThrowsAndMakesNoProviderCall()
    {
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Sub(1, SubscriptionState.Paused));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.PauseAsync(1));
        await _billingClient.DidNotReceive().PauseAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Resume_WhenPaused_ResumesAndPublishesStateChange()
    {
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Sub(1, SubscriptionState.Paused));
        _billingClient.ResumeAsync(1, Arg.Any<CancellationToken>()).Returns(Sub(1, SubscriptionState.Active));

        var result = await _service.ResumeAsync(1);

        Assert.Equal(SubscriptionState.Active, result.State);
        await _publisher.Received(1).Publish(Arg.Is<INotification>(n => n is SubscriptionStateChanged), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reactivate_WhenActive_ThrowsInvalidOperation()
    {
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Sub(1, SubscriptionState.Active));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ReactivateAsync(1));
    }

    [Fact]
    public async Task Publish_WhenHandlerThrows_DoesNotFailTheOperation()
    {
        _billingClient.GetPlanAsync(ProPlan, Arg.Any<CancellationToken>()).Returns(Plan(ProPlan));
        _billingClient.GetActiveSubscriptionAsync(UserRef, Arg.Any<CancellationToken>()).Returns((CustomerSubscription?)null);
        _billingClient.EnsureCustomerAsync(UserRef, UserRef, Arg.Any<CancellationToken>()).Returns(1);
        _billingClient.CreateSubscriptionAsync(1, ProPlan, Arg.Any<CancellationToken>()).Returns(Sub(1, SubscriptionState.Active));
        _publisher.Publish(Arg.Any<INotification>(), Arg.Any<CancellationToken>()).ThrowsAsync(new Exception("handler boom"));

        // Best-effort eventing: the subscription still stands even though the notification failed.
        var result = await _service.SubscribeAsync(UserRef, UserRef, ProPlan);

        Assert.Equal(1, result.Id);
    }
}
