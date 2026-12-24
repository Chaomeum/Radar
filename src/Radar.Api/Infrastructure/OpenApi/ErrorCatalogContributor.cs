using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Options;

namespace Radar.Api.Infrastructure.OpenApi;

/// <summary>Appends the catalogue of error codes (<see cref="ErrorCatalog"/>) to the description of every OpenAPI document, after the chassis has set it.</summary>
public sealed class ErrorCatalogContributor : IPostConfigureOptions<OpenApiOptions>
{
    /// <inheritdoc />
    public void PostConfigure(string? name, OpenApiOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.AddDocumentTransformer((document, _, _) =>
        {
            document.Info ??= new();
            document.Info.Description += ErrorCatalog.Describe();
            return Task.CompletedTask;
        });
    }
}
