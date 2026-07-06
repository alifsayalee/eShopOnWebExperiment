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

/// <summary>Request body for <see cref="RecordUsageEndpoint"/>.</summary>
public class RecordUsageRequest
{
    public int SubscriptionId { get; set; }
    public int Quantity { get; set; }
    public string? Memo { get; set; }
}

/// <summary>
/// UC2 — records metered usage against any subscription. Administrator-only, because it targets an
/// arbitrary subscription id (plan §4.1). Customer self-service usage is exposed in the storefront.
/// </summary>
public class RecordUsageEndpoint : IEndpoint<IResult, RecordUsageRequest, ISubscriptionService>
{
    public void AddRoute(IEndpointRouteBuilder app)
    {
        app.MapPost("api/subscription-usage",
            [Authorize(Roles = BlazorShared.Authorization.Constants.Roles.ADMINISTRATORS,
                AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)] async
            (RecordUsageRequest request, ISubscriptionService subscriptionService, CancellationToken cancellationToken) =>
                await HandleAsync(request, subscriptionService, cancellationToken))
            .Produces<UsageResultDto>()
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithTags("SubscriptionEndpoints");
    }

    public Task<IResult> HandleAsync(RecordUsageRequest request, ISubscriptionService subscriptionService) =>
        HandleAsync(request, subscriptionService, CancellationToken.None);

    public Task<IResult> HandleAsync(RecordUsageRequest request, ISubscriptionService subscriptionService,
        CancellationToken cancellationToken) =>
        SubscriptionApi.ExecuteAsync(async () =>
        {
            var result = await subscriptionService.RecordUsageAsync(
                request.SubscriptionId, request.Quantity, request.Memo, cancellationToken);
            return Results.Ok(result.ToDto());
        });
}
