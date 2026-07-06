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

/// <summary>
/// UC3 step 4 — commits a plan change. Requires the <c>PreviewToken</c> from a preview; a stale token
/// is rejected so the applied amount always matches the one previewed.
/// </summary>
public class PlanChangeEndpoint : IEndpoint<IResult, PlanChangeRequest, ISubscriptionService>
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public PlanChangeEndpoint(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public void AddRoute(IEndpointRouteBuilder app)
    {
        app.MapPost("api/subscription-plan-change",
            [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)] async
            (PlanChangeRequest request, ISubscriptionService subscriptionService, CancellationToken cancellationToken) =>
                await HandleAsync(request, subscriptionService, cancellationToken))
            .Produces<CustomerSubscriptionDto>()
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

            if (string.IsNullOrWhiteSpace(request.PreviewToken))
            {
                return Results.BadRequest(new { error = "PreviewToken is required — request a preview first (UC3)." });
            }

            var denied = await SubscriptionApi.EnsureCanManageAsync(subscriptionService,
                _httpContextAccessor.HttpContext?.User, request.SubscriptionId, cancellationToken);
            if (denied is not null)
            {
                return denied;
            }

            var updated = await subscriptionService.ChangePlanAsync(
                request.SubscriptionId, request.TargetPlanHandle, request.Immediate, request.PreviewToken, cancellationToken);
            return Results.Ok(updated.ToDto());
        });
}
