using FvIntegrityAi.Chassis.OpenApi;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Net.Http.Headers;
using Microsoft.OpenApi;
using Radar.Api.Infrastructure.RateLimiting;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;

namespace Radar.Api.Infrastructure.OpenApi;

/// <summary>
/// Documents the headers of the contract: <c>X-Radar-Tenant</c> on the endpoints that act for a tenant, <c>Retry-After</c> on the
/// 429 of the endpoints that create screenings and, only without JWT (local development), <c>X-Radar-Application</c> and
/// <c>X-Radar-Roles</c> so Swagger can play any caller.
/// </summary>
public sealed class RadarHeadersContributor(IConfiguration configuration) : IOpenApiContributor
{
    public void Configure(OpenApiOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var development = !configuration.GetValue<bool>("Jwt:Enabled");
        options.AddOperationTransformer((operation, context, _) =>
        {
            operation.Parameters ??= [];
            if (context.Description.ActionDescriptor.EndpointMetadata.Any(metadata => metadata is TenantScopedAttribute))
            {
                operation.Parameters.Add(Header(
                    TenantRules.TenantHeader,
                    "Code of the tenant the application acts for, for example demo-a. Optional if the application is linked to a single tenant."));
            }

            if (development)
            {
                operation.Parameters.Add(Header(
                    DevelopmentAuthenticationHandler.ApplicationHeader,
                    "Development only (no JWT): code of the calling application. Defaults to radar-dev-local."));
                operation.Parameters.Add(Header(
                    DevelopmentAuthenticationHandler.ApiKeyHeader,
                    "Development only (no JWT): local key that identifies the application (Radar:Development:ApiKeys), instead of X-Radar-Application."));
                operation.Parameters.Add(Header(
                    DevelopmentAuthenticationHandler.RolesHeader,
                    "Development only (no JWT): comma-separated roles, for example Screenings.Create,Screenings.Read. Without the header, all roles."));
            }

            if (context.Description.ActionDescriptor.EndpointMetadata.Any(metadata => metadata is CreatesScreeningsAttribute)
                && operation.Responses?.TryGetValue("429", out var tooMany) == true
                && tooMany is OpenApiResponse response)
            {
                response.Headers ??= new Dictionary<string, IOpenApiHeader>();
                response.Headers[HeaderNames.RetryAfter] = new OpenApiHeader
                {
                    Description = "Seconds to wait before retrying, when the tenant reached its limit of screenings a minute (RATE_LIMITED).",
                    Schema = new OpenApiSchema { Type = JsonSchemaType.Integer },
                };
            }

            return Task.CompletedTask;
        });
    }

    private static OpenApiParameter Header(string name, string description) => new()
    {
        Name = name,
        In = ParameterLocation.Header,
        Required = false,
        Description = description,
        Schema = new OpenApiSchema { Type = JsonSchemaType.String },
    };
}
