using System.Globalization;
using FvIntegrityAi.Chassis.Errors.AspNetCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Radar.Api.Suppliers;
using Radar.Api.Tenancy;

namespace Radar.Api.Infrastructure.RateLimiting;

/// <summary>
/// Limits per tenant the endpoints marked <see cref="CreatesScreeningsAttribute"/> (ADR 0011, step 4): past the limit it answers
/// 429 <c>RATE_LIMITED</c> with <c>Retry-After</c> and the action does not run. It is an action filter and not the rate limiting
/// middleware because the tenant is only known once <see cref="RequestContextFilter"/> has resolved it, inside MVC; running
/// after model validation also means an invalid request does not use up the limit.
/// </summary>
public sealed partial class CreationRateLimitFilter(CreationRateLimiter limiter, RequestContext requestContext, ILogger<CreationRateLimitFilter> logger) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        if (!limiter.IsEnabled
            || requestContext.TenantId is not { } tenantId
            || !context.ActionDescriptor.EndpointMetadata.Any(metadata => metadata is CreatesScreeningsAttribute)
            || limiter.TryAcquire(tenantId, Creations(context), out var retryAfter))
        {
            await next();
            return;
        }

        LogRateLimited(logger, requestContext.TenantCode, limiter.PermitLimit);
        var http = context.HttpContext;
        http.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        await ProblemResponses.WriteAsync(
            http,
            RadarErrors.RateLimited,
            $"The tenant reached its limit of {limiter.PermitLimit} screenings a minute. Retry after the seconds in Retry-After.");
        context.Result = new EmptyResult();
    }

    // A supplier batch creates one screening per supplier, so it costs that many; "all" is only known after reading the
    // portfolio, so it costs a whole window. Every other endpoint costs 1 (a monitoring run paces its own screenings).
    private int Creations(ActionExecutingContext context) =>
        context.ActionArguments.Values.OfType<ScreenSuppliersRequest>().FirstOrDefault() is { } batch
            ? batch.All ? limiter.PermitLimit : batch.SupplierIds?.Count ?? 1
            : 1;

    [LoggerMessage(Level = LogLevel.Information, Message = "Tenant {TenantCode} reached its limit of {Limit} screenings a minute; the request was rejected with 429")]
    private static partial void LogRateLimited(ILogger logger, string? tenantCode, int limit);
}
