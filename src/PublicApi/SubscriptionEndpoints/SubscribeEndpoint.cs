using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using MinimalApi.Endpoint;

namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

/// <summary>Request body for <see cref="SubscribeEndpoint"/>.</summary>
public class SubscribeRequest
{
    /// <summary>The plan handle to subscribe to (e.g. <c>eshop-pro</c> or <c>basic-plan</c>).</summary>
    public string? PlanHandle { get; set; }
}

/// <summary>
/// UC1 — the authenticated caller subscribes to a plan. The billing customer is keyed on the caller's
/// username (email), so repeated calls are idempotent and never create a second active enrollment.
/// </summary>
public class SubscribeEndpoint : IEndpoint<IResult, SubscribeRequest, ISubscriptionService>
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public SubscribeEndpoint(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public void AddRoute(IEndpointRouteBuilder app)
    {
        app.MapPost("api/subscriptions",
            [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)] async
            (SubscribeRequest request, ISubscriptionService subscriptionService, CancellationToken cancellationToken) =>
                await HandleAsync(request, subscriptionService, cancellationToken))
            .Produces<CustomerSubscriptionDto>()
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithTags("SubscriptionEndpoints");
    }

    public Task<IResult> HandleAsync(SubscribeRequest request, ISubscriptionService subscriptionService) =>
        HandleAsync(request, subscriptionService, CancellationToken.None);

    public Task<IResult> HandleAsync(SubscribeRequest request, ISubscriptionService subscriptionService,
        CancellationToken cancellationToken) =>
        SubscriptionApi.ExecuteAsync(async () =>
        {
            var userName = SubscriptionApi.UserName(_httpContextAccessor.HttpContext?.User);
            if (string.IsNullOrEmpty(userName))
            {
                return Results.Unauthorized();
            }

            if (string.IsNullOrWhiteSpace(request.PlanHandle))
            {
                return Results.BadRequest(new { error = "PlanHandle is required." });
            }

            var subscription = await subscriptionService.SubscribeAsync(userName, userName, request.PlanHandle, cancellationToken);
            return Results.Ok(subscription.ToDto());
        });
}
