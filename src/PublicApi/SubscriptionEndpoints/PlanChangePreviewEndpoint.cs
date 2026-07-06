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

/// <summary>Request body for the plan-change preview and commit endpoints.</summary>
public class PlanChangeRequest
{
    public int SubscriptionId { get; set; }
    public string? TargetPlanHandle { get; set; }

    /// <summary>True = apply now with proration; false = at next renewal without proration.</summary>
    public bool Immediate { get; set; } = true;

    /// <summary>Echo of the preview token; required only for the commit endpoint (stale-preview guard).</summary>
    public string? PreviewToken { get; set; }
}

/// <summary>UC3 step 2 — previews a plan change without committing (proration/effective date).</summary>
public class PlanChangePreviewEndpoint : IEndpoint<IResult, PlanChangeRequest, ISubscriptionService>
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public PlanChangePreviewEndpoint(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public void AddRoute(IEndpointRouteBuilder app)
    {
        app.MapPost("api/subscription-plan-change/preview",
            [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)] async
            (PlanChangeRequest request, ISubscriptionService subscriptionService, CancellationToken cancellationToken) =>
                await HandleAsync(request, subscriptionService, cancellationToken))
            .Produces<PlanChangePreviewDto>()
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithTags("SubscriptionEndpoints");
    }

    public Task<IResult> HandleAsync(PlanChangeRequest request, ISubscriptionService subscriptionService) =>
        HandleAsync(request, subscriptionService, CancellationToken.None);

    public Task<IResult> HandleAsync(PlanChangeRequest request, ISubscriptionService subscriptionService,
        CancellationToken cancellationToken) =>
        SubscriptionApi.ExecuteAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(request.TargetPlanHandle))
            {
                return Results.BadRequest(new { error = "TargetPlanHandle is required." });
            }

            var denied = await SubscriptionApi.EnsureCanManageAsync(subscriptionService,
                _httpContextAccessor.HttpContext?.User, request.SubscriptionId, cancellationToken);
            if (denied is not null)
            {
                return denied;
            }

            var preview = await subscriptionService.PreviewPlanChangeAsync(
                request.SubscriptionId, request.TargetPlanHandle, request.Immediate, cancellationToken);
            return Results.Ok(preview.ToDto());
        });
}
