using System;

namespace Microsoft.eShopWeb.ApplicationCore.Exceptions;

/// <summary>
/// Raised when the billing provider rejects a request or is unreachable. Carries a
/// customer-safe message plus (optionally) the provider HTTP status and raw payload for logging.
/// </summary>
public class BillingProviderException : Exception
{
    public BillingProviderException(string message) : base(message)
    {
    }

    public BillingProviderException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public BillingProviderException(string message, int? statusCode, string? providerBody, Exception? innerException)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        ProviderBody = providerBody;
    }

    /// <summary>The HTTP status code returned by the billing provider, when available.</summary>
    public int? StatusCode { get; }

    /// <summary>The raw response body returned by the billing provider, when available.</summary>
    public string? ProviderBody { get; }
}
