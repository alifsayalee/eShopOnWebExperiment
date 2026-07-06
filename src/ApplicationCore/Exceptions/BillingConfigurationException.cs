using System;

namespace Microsoft.eShopWeb.ApplicationCore.Exceptions;

/// <summary>
/// Raised when the billing integration is misconfigured — a missing API key, or a configured
/// product/component handle that does not resolve to the expected entity in the provider.
/// Points the operator back at the sandbox seed (see plan UC0) rather than enrolling against a guess.
/// </summary>
public class BillingConfigurationException : Exception
{
    public BillingConfigurationException(string message) : base(message)
    {
    }

    public BillingConfigurationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
