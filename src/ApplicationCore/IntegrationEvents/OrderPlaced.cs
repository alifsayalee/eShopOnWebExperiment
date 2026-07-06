using MediatR;

namespace Microsoft.eShopWeb.ApplicationCore.IntegrationEvents;

/// <summary>
/// Published in-process (best-effort — plan §2.5) when an eShopOnWeb order is created. Drives the
/// automatic "one order placed → one billable unit" usage hook (UC2 / §8): a handler records one
/// unit of metered usage against the buyer's active subscription, if they have one. Publication and
/// handling are best-effort and must never block or roll back the order lifecycle.
/// </summary>
public class OrderPlaced : INotification
{
    public OrderPlaced(string buyerId, int orderId)
    {
        BuyerId = buyerId;
        OrderId = orderId;
    }

    /// <summary>The order's buyer id — the eShopOnWeb username/email, the billing customer reference.</summary>
    public string BuyerId { get; }

    public int OrderId { get; }
}
