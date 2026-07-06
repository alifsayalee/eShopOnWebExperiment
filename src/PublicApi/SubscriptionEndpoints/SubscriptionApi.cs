using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate;
using Microsoft.eShopWeb.ApplicationCore.Exceptions;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;

namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

/// <summary>
/// Shared helpers for the subscription endpoints: uniform exception→status mapping and ownership checks
/// so a customer can only act on their own subscription (defense against IDOR — plan §2.4).
/// </summary>
public static class SubscriptionApi
{
    /// <summary>Runs an endpoint body, mapping domain exceptions to appropriate HTTP results.</summary>
    public static async Task<IResult> ExecuteAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (BillingConfigurationException ex)
        {
            // Integration/config problem (e.g. stale handles) — points back at UC0.
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status500InternalServerError);
        }
        catch (BillingProviderException ex)
        {
            // The provider rejected or was unreachable.
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status502BadGateway);
        }
        catch (ArgumentException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    }

    public static bool IsAdministrator(ClaimsPrincipal? user) =>
        user is not null && user.IsInRole(BlazorShared.Authorization.Constants.Roles.ADMINISTRATORS);

    public static string? UserName(ClaimsPrincipal? user) => user?.Identity?.Name;

    /// <summary>
    /// Ensures the caller may act on <paramref name="subscriptionId"/>: administrators may act on any
    /// subscription; other users only on one whose customer reference matches their username. Returns
    /// null when authorized, otherwise the IResult to return (404 to avoid leaking existence).
    /// </summary>
    public static async Task<IResult?> EnsureCanManageAsync(ISubscriptionService service, ClaimsPrincipal? user,
        int subscriptionId, CancellationToken cancellationToken)
    {
        if (IsAdministrator(user))
        {
            return null;
        }

        var userName = UserName(user);
        if (string.IsNullOrEmpty(userName))
        {
            return Results.Unauthorized();
        }

        CustomerSubscription subscription = await service.GetSubscriptionAsync(subscriptionId, cancellationToken);
        if (!string.Equals(subscription.CustomerReference, userName, StringComparison.OrdinalIgnoreCase))
        {
            return Results.NotFound(new { error = $"Subscription {subscriptionId} was not found for the current user." });
        }

        return null;
    }
}
