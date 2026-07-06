using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MaxioAdvancedBilling;
using MaxioAdvancedBilling.Core.Authentication.Basic;
using MaxioAdvancedBilling.Core.ErrorResponse;
using MaxioAdvancedBilling.Core.Exceptions;
using MaxioAdvancedBilling.Models;
using MaxioAdvancedBilling.Servers;
using MaxioEnums = MaxioAdvancedBilling.Models.Enums;
using Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate;
using Microsoft.eShopWeb.ApplicationCore.Exceptions;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.Infrastructure.Configuration;
using Microsoft.Extensions.Options;
using DomainSubscriptionState = Microsoft.eShopWeb.ApplicationCore.Entities.SubscriptionAggregate.SubscriptionState;

namespace Microsoft.eShopWeb.Infrastructure.Services;

/// <summary>
/// The single integration point with Maxio Advanced Billing (plan §2.2). Implements the
/// provider-agnostic <see cref="IBillingClient"/> over the Maxio SDK, built on an injected
/// <see cref="HttpClient"/> (via <c>IHttpClientFactory</c>). This is the only class that references the
/// Maxio SDK, and the only place that resolves the outbound base URL from <see cref="MaxioSettings"/> —
/// an explicit <c>Maxio:BaseUrl</c> always wins, otherwise the host is derived from the subdomain and
/// region (plan §2.3/§4.3). All provider results are normalized to domain read-models and all provider
/// failures are surfaced as <see cref="BillingProviderException"/> / <see cref="BillingConfigurationException"/>.
/// </summary>
public class MaxioBillingClient : IBillingClient
{
    private const string UsdCurrency = "USD";

    private readonly MaxioSettings _settings;
    private readonly IAppLogger<MaxioBillingClient> _logger;
    private readonly MaxioAdvancedBillingClient _client;

    public MaxioBillingClient(HttpClient httpClient, IOptions<MaxioSettings> settings,
        IAppLogger<MaxioBillingClient> logger)
    {
        _settings = settings.Value;
        _logger = logger;

        if (string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            throw new BillingConfigurationException(
                "Maxio API key is not configured. Set 'Maxio:ApiKey' in user-secrets (never in source or appsettings).");
        }

        _client = new MaxioAdvancedBillingClient(httpClient, BuildOptions(_settings));
    }

    /// <summary>
    /// Builds SDK options, resolving the target server from configuration. An explicit
    /// <c>Maxio:BaseUrl</c> is applied verbatim (it wins); otherwise the site subdomain fills the
    /// region-derived host template. This honors the hard requirement in plan §2.3.
    /// </summary>
    private static MaxioAdvancedBillingClientOptions BuildOptions(MaxioSettings settings)
    {
        var options = new MaxioAdvancedBillingClientOptions
        {
            Environment = settings.IsEuRegion ? ServerEnvironment.Eu : ServerEnvironment.Us,
            BasicAuth = new BasicAuthCredentials { Username = settings.ApiKey!, Password = "x" },
        };

        // The US and EU region options are distinct nested types, so set each on its own branch.
        // An explicit BaseUrl is applied verbatim (no {site} substitution) and always wins (plan §2.3).
        if (settings.IsEuRegion)
        {
            var eu = options.Server.Production.Eu;
            if (settings.HasExplicitBaseUrl) eu.BaseUrl = settings.ResolveBaseUrl(); else eu.Site = settings.Subdomain!;
        }
        else
        {
            var us = options.Server.Production.Us;
            if (settings.HasExplicitBaseUrl) us.BaseUrl = settings.ResolveBaseUrl(); else us.Site = settings.Subdomain!;
        }

        return options;
    }

    public async Task<IReadOnlyList<SubscriptionPlan>> ListPlansAsync(CancellationToken cancellationToken = default)
    {
        var products = await InvokeAsync(() => _client.ProductFamilies.ListProductsForProductFamily(
            productFamilyId: _settings.ProductFamilyId.ToString(CultureInfo.InvariantCulture),
            dateField: null, filter: null, startDate: null, endDate: null,
            startDatetime: null, endDatetime: null, includeArchived: false,
            include: null, page: 1, perPage: 200, ct: cancellationToken),
            "list plans", cancellationToken);

        return products
            .Select(p => p.Product)
            .Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Handle))
            .Select(MapPlan)
            .ToList();
    }

    public async Task<SubscriptionPlan?> GetPlanAsync(string productHandle, CancellationToken cancellationToken = default)
    {
        var plans = await ListPlansAsync(cancellationToken);
        return plans.FirstOrDefault(p => string.Equals(p.Handle, productHandle, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<MeteredComponentInfo> GetMeteredComponentAsync(CancellationToken cancellationToken = default)
    {
        var handle = _settings.MeteredComponentHandle;
        if (string.IsNullOrWhiteSpace(handle))
        {
            throw new BillingConfigurationException("Maxio:MeteredComponentHandle is not configured (plan §5).");
        }

        Component component;
        try
        {
            var response = await _client.Components.FindComponent(handle, cancellationToken);
            component = response.Component;
        }
        catch (SdkException<RawError> ex) when (ex.Error.StatusCode == HttpStatusCode.NotFound)
        {
            throw new BillingConfigurationException(
                $"The configured usage component handle '{handle}' does not resolve in the billing provider (plan UC0).");
        }
        catch (Exception ex) when (TryDescribeSdkException(ex, out var status, out var body))
        {
            throw Wrap("read metered component", status, body, ex);
        }

        var kind = component.Kind?.Value ?? string.Empty;
        return new MeteredComponentInfo
        {
            Id = component.Id ?? 0,
            Handle = component.Handle ?? handle,
            Name = component.Name ?? string.Empty,
            Kind = kind,
            PricingScheme = component.PricingScheme?.Value,
            UnitPrice = ParseUnitPrice(component.UnitPrice, component.PricePerUnitInCents),
            IsMetered = string.Equals(kind, "metered_component", StringComparison.OrdinalIgnoreCase),
        };
    }

    public async Task<int> EnsureCustomerAsync(string userReference, string email, CancellationToken cancellationToken = default)
    {
        var existing = await FindCustomerIdByReferenceAsync(userReference, cancellationToken);
        if (existing is not null)
        {
            return existing.Value;
        }

        var request = new CreateCustomerRequest
        {
            Customer = new CreateCustomer
            {
                FirstName = DeriveFirstName(email, userReference),
                LastName = "eShopOnWeb",
                Email = string.IsNullOrWhiteSpace(email) ? userReference : email,
                Reference = userReference,
            }
        };

        var created = await InvokeAsync(() => _client.Customers.CreateCustomer(request, cancellationToken),
            "create customer", cancellationToken);

        return RequireId(created.Customer?.Id, "customer");
    }

    public async Task<IReadOnlyList<CustomerSubscription>> ListSubscriptionsAsync(string userReference, CancellationToken cancellationToken = default)
    {
        var customerId = await FindCustomerIdByReferenceAsync(userReference, cancellationToken);
        if (customerId is null)
        {
            return Array.Empty<CustomerSubscription>();
        }

        var subscriptions = await InvokeAsync(
            () => _client.Customers.ListCustomerSubscriptions(customerId.Value, cancellationToken),
            "list customer subscriptions", cancellationToken);

        return subscriptions
            .Select(s => s.Subscription)
            .Where(s => s is not null)
            .Select(s => MapSubscription(s!, userReference))
            .ToList();
    }

    public async Task<CustomerSubscription?> GetActiveSubscriptionAsync(string userReference, CancellationToken cancellationToken = default)
    {
        var subscriptions = await ListSubscriptionsAsync(userReference, cancellationToken);
        return subscriptions.FirstOrDefault(s => s.IsActive && IsManagedPlan(s.ProductHandle));
    }

    public async Task<CustomerSubscription> GetSubscriptionAsync(int subscriptionId, CancellationToken cancellationToken = default)
    {
        var response = await InvokeAsync(
            () => _client.Subscriptions.ReadSubscription(subscriptionId, include: null, ct: cancellationToken),
            "read subscription", cancellationToken);

        return MapSubscription(RequireSubscription(response), null);
    }

    public async Task<CustomerSubscription> CreateSubscriptionAsync(int customerId, string productHandle, CancellationToken cancellationToken = default)
    {
        var request = new CreateSubscriptionRequest
        {
            Subscription = new CreateSubscription
            {
                ProductHandle = productHandle,
                CustomerId = customerId,
                // No payment attributes: the demo plans have "requires payment method" off (plan UC0).
                // Use remittance (invoice) collection so the first period is invoiced rather than
                // auto-charged — this lets a priced plan be subscribed without any card on file.
                PaymentCollectionMethod = MaxioEnums.CollectionMethod.Remittance,
            }
        };

        var response = await InvokeAsync(() => _client.Subscriptions.CreateSubscription(request, cancellationToken),
            "create subscription", cancellationToken);

        return MapSubscription(RequireSubscription(response), null);
    }

    public async Task<UsageResult> RecordUsageAsync(int subscriptionId, int quantity, string? memo, CancellationToken cancellationToken = default)
    {
        var componentHandle = ComponentHandleForUsage();

        var request = new CreateUsageRequest
        {
            Usage = new CreateUsage { Quantity = quantity, Memo = memo }
        };

        await InvokeAsync(() => _client.SubscriptionComponents.CreateUsage(
            subscriptionIdOrReference: subscriptionId,
            componentId: $"handle:{componentHandle}",
            body: request, ct: cancellationToken),
            "record usage", cancellationToken);

        // Read back the running period-to-date total best-effort: if it fails, the record still stands
        // and the total is reported as unavailable rather than failing the operation (plan UC2).
        int? total = await TryGetUsageTotalAsync(subscriptionId, cancellationToken);

        return new UsageResult
        {
            QuantityRecorded = quantity,
            ComponentHandle = componentHandle,
            PeriodToDateTotal = total,
            Memo = memo,
        };
    }

    public Task<int?> GetUsageTotalAsync(int subscriptionId, CancellationToken cancellationToken = default) =>
        TryGetUsageTotalAsync(subscriptionId, cancellationToken);

    public async Task<PlanChangePreview> PreviewPlanChangeAsync(int subscriptionId, string targetProductHandle, bool immediate, CancellationToken cancellationToken = default)
    {
        var subscription = RequireSubscription(await InvokeAsync(
            () => _client.Subscriptions.ReadSubscription(subscriptionId, include: null, ct: cancellationToken),
            "read subscription", cancellationToken));

        var targetPlan = await GetPlanAsync(targetProductHandle, cancellationToken)
            ?? throw new BillingConfigurationException(
                $"The target plan handle '{targetProductHandle}' does not resolve in the billing provider (plan UC0).");

        long newPlanPriceInCents = (long)Math.Round(targetPlan.Price * 100m, MidpointRounding.AwayFromZero);
        long prorationInCents = 0;
        DateTimeOffset? effectiveDate;

        if (immediate)
        {
            var previewRequest = new SubscriptionMigrationPreviewRequest
            {
                Migration = new SubscriptionMigrationPreviewOptions
                {
                    ProductHandle = targetProductHandle,
                    PreservePeriod = true, // immediate change with proration
                }
            };

            var preview = await InvokeAsync(
                () => _client.SubscriptionProducts.PreviewSubscriptionProductMigration(subscriptionId, previewRequest, cancellationToken),
                "preview plan change", cancellationToken);

            var migration = preview.Migration;
            prorationInCents = migration?.PaymentDueInCents ?? migration?.ChargeInCents ?? 0;
            effectiveDate = DateTimeOffset.UtcNow;
        }
        else
        {
            // At renewal, no proration; the new price takes effect at the next period boundary.
            effectiveDate = subscription.CurrentPeriodEndsAt ?? subscription.NextAssessmentAt;
        }

        var currentHandle = subscription.Product?.Handle ?? string.Empty;
        return new PlanChangePreview
        {
            SubscriptionId = subscriptionId,
            CurrentPlanHandle = currentHandle,
            TargetPlanHandle = targetProductHandle,
            Immediate = immediate,
            ProrationAmount = prorationInCents / 100m,
            NewPlanPrice = newPlanPriceInCents / 100m,
            Currency = UsdCurrency,
            EffectiveDate = effectiveDate,
            Token = BuildPreviewToken(subscriptionId, currentHandle, targetProductHandle, immediate, prorationInCents, newPlanPriceInCents),
        };
    }

    public async Task<CustomerSubscription> ChangePlanAsync(int subscriptionId, string targetProductHandle, bool immediate, CancellationToken cancellationToken = default)
    {
        if (immediate)
        {
            var request = new SubscriptionProductMigrationRequest
            {
                Migration = new SubscriptionProductMigration
                {
                    ProductHandle = targetProductHandle,
                    PreservePeriod = true, // immediate change with proration
                }
            };

            var response = await InvokeAsync(
                () => _client.SubscriptionProducts.MigrateSubscriptionProduct(subscriptionId, request, cancellationToken),
                "change plan", cancellationToken);

            return MapSubscription(RequireSubscription(response), null);
        }

        // Delayed (at-renewal) product change — no proration, applied at the next renewal.
        var updateRequest = new UpdateSubscriptionRequest
        {
            Subscription = new UpdateSubscription
            {
                ProductHandle = targetProductHandle,
                ProductChangeDelayed = true,
            }
        };

        var updated = await InvokeAsync(
            () => _client.Subscriptions.UpdateSubscription(subscriptionId, updateRequest, cancellationToken),
            "schedule plan change", cancellationToken);

        return MapSubscription(RequireSubscription(updated), null);
    }

    public async Task<CustomerSubscription> PauseAsync(int subscriptionId, CancellationToken cancellationToken = default)
    {
        var response = await InvokeAsync(
            () => _client.SubscriptionStatus.PauseSubscription(subscriptionId, new PauseRequest(), cancellationToken),
            "pause subscription", cancellationToken);

        return MapSubscription(RequireSubscription(response), null);
    }

    public async Task<CustomerSubscription> ResumeAsync(int subscriptionId, CancellationToken cancellationToken = default)
    {
        var response = await InvokeAsync(
            () => _client.SubscriptionStatus.ResumeSubscription(subscriptionId, calendarBillingResumptionCharge: null, ct: cancellationToken),
            "resume subscription", cancellationToken);

        return MapSubscription(RequireSubscription(response), null);
    }

    public async Task<CustomerSubscription> CancelAsync(int subscriptionId, bool immediate, string? reason, CancellationToken cancellationToken = default)
    {
        var options = new CancellationOptions { CancellationMessage = reason };

        if (immediate)
        {
            var response = await InvokeAsync(
                () => _client.SubscriptionStatus.CancelSubscription(subscriptionId, new CancellationRequest { Subscription = options }, cancellationToken),
                "cancel subscription", cancellationToken);

            return MapSubscription(RequireSubscription(response), null);
        }

        // End-of-period cancellation: the dedicated endpoint returns only a message, so re-read the
        // subscription to report its authoritative state (it stays live with cancel-at-period set).
        await InvokeAsync(
            () => _client.SubscriptionStatus.InitiateDelayedCancellation(subscriptionId, new CancellationRequest { Subscription = options }, cancellationToken),
            "schedule end-of-period cancellation", cancellationToken);

        return await GetSubscriptionAsync(subscriptionId, cancellationToken);
    }

    public async Task<CustomerSubscription> ReactivateAsync(int subscriptionId, CancellationToken cancellationToken = default)
    {
        var response = await InvokeAsync(
            () => _client.SubscriptionStatus.ReactivateSubscription(subscriptionId, new ReactivateSubscriptionRequest(), cancellationToken),
            "reactivate subscription", cancellationToken);

        return MapSubscription(RequireSubscription(response), null);
    }

    // ---- mapping helpers -------------------------------------------------------------------------

    private SubscriptionPlan MapPlan(Product product) => new()
    {
        Handle = product.Handle ?? string.Empty,
        ProductId = product.Id ?? 0,
        Name = product.Name ?? string.Empty,
        Description = product.Description,
        Price = CentsToDecimal(product.PriceInCents),
        Currency = UsdCurrency,
        Interval = product.Interval ?? 1,
        IntervalUnit = product.IntervalUnit?.Value ?? string.Empty,
        RequiresPaymentMethod = product.RequireCreditCard ?? false,
    };

    private CustomerSubscription MapSubscription(Subscription s, string? knownReference) => new()
    {
        Id = s.Id ?? 0,
        CustomerId = s.Customer?.Id ?? 0,
        CustomerReference = knownReference ?? s.Customer?.Reference ?? string.Empty,
        State = s.State?.Value ?? DomainSubscriptionState.Unknown,
        ProductHandle = s.Product?.Handle ?? string.Empty,
        ProductName = s.Product?.Name ?? string.Empty,
        Price = CentsToDecimal(s.Product?.PriceInCents ?? s.ProductPriceInCents),
        Currency = UsdCurrency,
        CurrentPeriodEndsAt = s.CurrentPeriodEndsAt ?? s.NextAssessmentAt,
        CanceledAt = s.CanceledAt,
        CancelAtEndOfPeriod = s.CancelAtEndOfPeriod ?? false,
    };

    private async Task<int?> TryGetUsageTotalAsync(int subscriptionId, CancellationToken cancellationToken)
    {
        try
        {
            var componentHandle = ComponentHandleForUsage();

            // Bound the read to the current billing period so the total reflects "period-to-date".
            DateTimeOffset? periodStart = null;
            try
            {
                var sub = RequireSubscription(await _client.Subscriptions.ReadSubscription(subscriptionId, include: null, ct: cancellationToken));
                periodStart = sub.CurrentPeriodStartedAt;
            }
            catch (Exception ex) when (TryDescribeSdkException(ex, out _, out _))
            {
                // Fall through and read all usages if the period bounds can't be fetched.
                _logger.LogWarning("Could not read current period for subscription {SubscriptionId}; summing all usages.", subscriptionId);
            }

            var usages = await _client.SubscriptionComponents.ListUsages(
                subscriptionIdOrReference: subscriptionId,
                componentId: $"handle:{componentHandle}",
                sinceId: null, maxId: null,
                sinceDate: periodStart, untilDate: null,
                page: 1, perPage: 200, ct: cancellationToken);

            int total = 0;
            foreach (var usageResponse in usages)
            {
                var quantity = usageResponse.Usage?.Quantity;
                if (quantity is not null && quantity.TryGetInt(out var value))
                {
                    total += value;
                }
                else if (quantity is not null && quantity.TryGetString(out var text)
                         && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                {
                    total += parsed;
                }
            }

            return total;
        }
        catch (Exception ex) when (TryDescribeSdkException(ex, out var status, out var body))
        {
            _logger.LogWarning("Reading usage total for subscription {SubscriptionId} failed ({Status}): {Body}",
                subscriptionId, status?.ToString() ?? "n/a", Truncate(body));
            return null;
        }
    }

    private async Task<int?> FindCustomerIdByReferenceAsync(string userReference, CancellationToken cancellationToken)
    {
        try
        {
            var response = await _client.Customers.ReadCustomerByReference(userReference, cancellationToken);
            return response.Customer?.Id;
        }
        catch (SdkException<RawError> ex) when (ex.Error.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        catch (Exception ex) when (TryDescribeSdkException(ex, out var status, out var body))
        {
            throw Wrap("look up customer", status, body, ex);
        }
    }

    private string ComponentHandleForUsage()
    {
        if (string.IsNullOrWhiteSpace(_settings.MeteredComponentHandle))
        {
            throw new BillingConfigurationException("Maxio:MeteredComponentHandle is not configured (plan §5).");
        }

        return _settings.MeteredComponentHandle!;
    }

    private bool IsManagedPlan(string productHandle) =>
        string.Equals(productHandle, _settings.DefaultProductHandle, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(productHandle, _settings.AlternateProductHandle, StringComparison.OrdinalIgnoreCase);

    private static string BuildPreviewToken(int subscriptionId, string currentHandle, string targetHandle,
        bool immediate, long prorationInCents, long newPlanPriceInCents) =>
        string.Join("|", subscriptionId, currentHandle, targetHandle, immediate ? "now" : "renewal",
            prorationInCents, newPlanPriceInCents);

    private static decimal CentsToDecimal(long? cents) => (cents ?? 0) / 100m;

    private static decimal? ParseUnitPrice(string? unitPrice, long? pricePerUnitInCents)
    {
        if (!string.IsNullOrWhiteSpace(unitPrice) &&
            decimal.TryParse(unitPrice, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return pricePerUnitInCents.HasValue ? pricePerUnitInCents.Value / 100m : null;
    }

    private static string DeriveFirstName(string email, string userReference)
    {
        var source = string.IsNullOrWhiteSpace(email) ? userReference : email;
        var at = source.IndexOf('@');
        var local = at > 0 ? source[..at] : source;
        return string.IsNullOrWhiteSpace(local) ? "eShopOnWeb" : local;
    }

    // ---- provider result guards & error normalization --------------------------------------------

    private static Subscription RequireSubscription(SubscriptionResponse response) =>
        response.Subscription ?? throw new BillingProviderException(
            "The billing provider returned an empty subscription response.");

    private static int RequireId(int? id, string entity) =>
        id ?? throw new BillingProviderException($"The billing provider returned a {entity} without an id.");

    /// <summary>
    /// Invokes a provider call and normalizes any SDK exception to <see cref="BillingProviderException"/>.
    /// Cancellation propagates untouched; only SDK exceptions are wrapped.
    /// </summary>
    private async Task<T> InvokeAsync<T>(Func<Task<T>> operation, string action, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await operation();
        }
        catch (Exception ex) when (TryDescribeSdkException(ex, out var status, out var body))
        {
            _logger.LogWarning("Maxio {Action} failed ({Status}): {Body}", action, status?.ToString() ?? "n/a", Truncate(body));
            throw Wrap(action, status, body, ex);
        }
    }

    private static BillingProviderException Wrap(string action, int? status, string? body, Exception inner) =>
        new($"The billing provider rejected the '{action}' request.", status, body, inner);

    /// <summary>
    /// True when <paramref name="ex"/> is an <c>SdkException&lt;TError&gt;</c> (any TError). Extracts the
    /// HTTP status and raw body from either a <see cref="RawError"/> or a typed <see cref="ApiError"/>.
    /// </summary>
    private static bool TryDescribeSdkException(Exception ex, out int? statusCode, out string? body)
    {
        statusCode = null;
        body = null;

        var type = ex.GetType();
        if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(SdkException<>))
        {
            return false;
        }

        var error = type.GetProperty("Error")?.GetValue(ex);
        switch (error)
        {
            case RawError raw:
                statusCode = (int)raw.StatusCode;
                body = raw.ReadAsString();
                break;
            case ApiError api when api.TryGetRawError(out var rawFromApi):
                statusCode = (int)rawFromApi.StatusCode;
                body = rawFromApi.ReadAsString();
                break;
            case ApiError api:
                // A typed (e.g. 422) error with no raw fallback: surface its payload so provider
                // validation messages (e.g. "No payment method on file") reach the caller.
                body = ExtractTypedErrorBody(api);
                break;
        }

        return true;
    }

    /// <summary>
    /// Reflectively serializes a typed <see cref="ApiError"/>'s payload by invoking its generated
    /// <c>TryGet*</c> accessor. Returns null if no payload is present. Robust across all operation
    /// error types without hard-coding each one.
    /// </summary>
    private static string? ExtractTypedErrorBody(ApiError error)
    {
        foreach (var method in error.GetType().GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            if (!method.Name.StartsWith("TryGet", StringComparison.Ordinal) ||
                method.Name == nameof(ApiError.TryGetRawError) ||
                method.ReturnType != typeof(bool))
            {
                continue;
            }

            var parameters = method.GetParameters();
            if (parameters.Length != 1 || !parameters[0].IsOut)
            {
                continue;
            }

            var args = new object?[] { null };
            try
            {
                if (method.Invoke(error, args) is true && args[0] is not null)
                {
                    return System.Text.Json.JsonSerializer.Serialize(args[0]);
                }
            }
            catch
            {
                // Ignore a reflection/serialization hiccup — fall through to the next accessor.
            }
        }

        return null;
    }

    private static string Truncate(string? body, int max = 500)
    {
        if (string.IsNullOrEmpty(body))
        {
            return string.Empty;
        }

        return body.Length <= max ? body : body[..max] + "…";
    }
}
