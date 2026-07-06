using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using MinimalApi.Endpoint;

namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

/// <summary>
/// UC1 step 1 — lists the subscribable plans. Anonymous, mirroring the catalog list endpoints.
/// </summary>
public class ListPlansEndpoint : IEndpoint<IResult, ISubscriptionService>
{
    public void AddRoute(IEndpointRouteBuilder app)
    {
        app.MapGet("api/subscription-plans",
            async (ISubscriptionService subscriptionService, CancellationToken cancellationToken) =>
                await HandleAsync(subscriptionService, cancellationToken))
            .Produces<List<SubscriptionPlanDto>>()
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithTags("SubscriptionEndpoints");
    }

    public Task<IResult> HandleAsync(ISubscriptionService subscriptionService) =>
        HandleAsync(subscriptionService, CancellationToken.None);

    public Task<IResult> HandleAsync(ISubscriptionService subscriptionService, CancellationToken cancellationToken) =>
        SubscriptionApi.ExecuteAsync(async () =>
        {
            var plans = await subscriptionService.ListPlansAsync(cancellationToken);
            return Results.Ok(plans.Select(p => p.ToDto()).ToList());
        });
}
