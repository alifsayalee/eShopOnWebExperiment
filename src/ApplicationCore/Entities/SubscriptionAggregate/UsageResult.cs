namespace Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate;

/// <summary>
/// The outcome of recording metered usage (UC2). The running period-to-date total is best-effort:
/// if the read-back after a successful record fails, the record still stands and the total is left
/// null rather than failing the whole operation (plan UC2 failure scenarios).
/// </summary>
public class UsageResult
{
    /// <summary>Quantity that was recorded on this call.</summary>
    public int QuantityRecorded { get; init; }

    /// <summary>Component the usage was recorded against.</summary>
    public string ComponentHandle { get; init; } = string.Empty;

    /// <summary>Running period-to-date total for the component, or null if it could not be read back.</summary>
    public int? PeriodToDateTotal { get; init; }

    public string? Memo { get; init; }
}
