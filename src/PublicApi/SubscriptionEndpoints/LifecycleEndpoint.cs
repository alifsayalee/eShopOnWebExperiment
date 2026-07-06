using System;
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

/// <summary>Request body for <see cref="LifecycleEndpoint"/>.</summary>
public class LifecycleRequest
{
    public int SubscriptionId { get; set; }

    /// <summary>One of: <c>pause</c>, <c>resume</c>, <c>cancel</c>, <c>reactivate</c>.</summary>
    public string? Action { get; set; }

    /// <summary>For <c>cancel</c>: true = immediate, false = at end of period.</summary>
    public bool Immediate { get; set; } = true;

    public string? Reason { get; set; }
}

/// <summary>UC4 — one surface for the four lifecycle transitions (pause / resume / cancel / reactivate).</summary>
public class LifecycleEndpoint : IEndpoint<IResult, LifecycleRequest, ISubscriptionService>
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public LifecycleEndpoint(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public void AddRoute(IEndpointRouteBuilder app)
    {
        app.MapPost("api/subscription-lifecycle",
            [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)] async
            (LifecycleRequest request, ISubscriptionService subscriptionService, CancellationToken cancellationToken) =>
                await HandleAsync(request, subscriptionService, cancellationToken))
            .Produces<CustomerSubscriptionDto>()
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithTags("SubscriptionEndpoints");
    }

    public Task<IResult> HandleAsync(LifecycleRequest request, ISubscriptionService subscriptionService) =>
        HandleAsync(request, subscriptionService, CancellationToken.None);

    public Task<IResult> HandleAsync(LifecycleRequest request, ISubscriptionService subscriptionService,
        CancellationToken cancellationToken) =>
        SubscriptionApi.ExecuteAsync(async () =>
        {
            var action = request.Action?.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(action))
            {
                return Results.BadRequest(new { error = "Action is required (pause, resume, cancel, or reactivate)." });
            }

            var denied = await SubscriptionApi.EnsureCanManageAsync(subscriptionService,
                _httpContextAccessor.HttpContext?.User, request.SubscriptionId, cancellationToken);
            if (denied is not null)
            {
                return denied;
            }

            var updated = action switch
            {
                "pause" => await subscriptionService.PauseAsync(request.SubscriptionId, cancellationToken),
                "resume" => await subscriptionService.ResumeAsync(request.SubscriptionId, cancellationToken),
                "cancel" => await subscriptionService.CancelAsync(request.SubscriptionId, request.Immediate, request.Reason, cancellationToken),
                "reactivate" => await subscriptionService.ReactivateAsync(request.SubscriptionId, cancellationToken),
                _ => throw new ArgumentException($"Unknown lifecycle action '{request.Action}'.", nameof(request)),
            };

            return Results.Ok(updated.ToDto());
        });
}
