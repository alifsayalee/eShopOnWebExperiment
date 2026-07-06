using System;

namespace Microsoft.eShopWeb.Infrastructure.Configuration;

/// <summary>
/// Typed options for the Maxio Advanced Billing integration (bound from the <c>Maxio</c> configuration
/// section — plan §2.3/§5). Only <see cref="ApiKey"/> is sensitive and lives in user-secrets; the rest
/// is environment metadata. The outbound target server is configurable: an explicit <see cref="BaseUrl"/>
/// always wins, otherwise the host is derived from <see cref="Subdomain"/> and the region
/// <see cref="Environment"/> — so the same build can hit production, a sandbox tenant, or a local mock
/// purely through configuration.
/// </summary>
public class MaxioSettings
{
    /// <summary>Maxio API key (HTTP Basic username; password is the literal "x"). Secret — user-secrets only.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Maxio site subdomain, e.g. <c>apimatic-hackathon</c>.</summary>
    public string? Subdomain { get; set; }

    /// <summary>Maxio data-center region — <c>US</c> or <c>EU</c>. NOT the deployment target (plan §2.3).</summary>
    public string Environment { get; set; } = "US";

    /// <summary>
    /// Optional explicit outbound base URL. When set it WINS over the subdomain-derived host, so the
    /// same build can target prod / a dev tenant / a local mock (plan §2.3). Leave empty to derive.
    /// </summary>
    public string? BaseUrl { get; set; }

    public string? ProductFamilyHandle { get; set; }
    public int ProductFamilyId { get; set; }

    public string? DefaultProductHandle { get; set; }
    public int DefaultProductId { get; set; }

    public string? AlternateProductHandle { get; set; }
    public int AlternateProductId { get; set; }

    public string? MeteredComponentHandle { get; set; }
    public int MeteredComponentId { get; set; }

    /// <summary>True when the configured region is the EU data center.</summary>
    public bool IsEuRegion => string.Equals(Environment, "EU", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Resolves the effective outbound base URL: the explicit <see cref="BaseUrl"/> verbatim when set,
    /// otherwise the host derived from <see cref="Subdomain"/> and region. This is the single place
    /// retargeting happens (plan §2.2/§4.3).
    /// </summary>
    public string ResolveBaseUrl()
    {
        if (!string.IsNullOrWhiteSpace(BaseUrl))
        {
            return BaseUrl.Trim();
        }

        if (string.IsNullOrWhiteSpace(Subdomain))
        {
            throw new InvalidOperationException(
                "Maxio target server is not configured: set either 'Maxio:BaseUrl' or 'Maxio:Subdomain'.");
        }

        return IsEuRegion
            ? $"https://{Subdomain}.ebilling.maxio.com"
            : $"https://{Subdomain}.chargify.com";
    }

    /// <summary>True when an explicit base-URL override is configured (it wins over the subdomain host).</summary>
    public bool HasExplicitBaseUrl => !string.IsNullOrWhiteSpace(BaseUrl);
}
