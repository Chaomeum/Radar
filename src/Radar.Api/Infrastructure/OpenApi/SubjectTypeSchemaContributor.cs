using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Options;
using Radar.Contracts;

namespace Radar.Api.Infrastructure.OpenApi;

/// <summary>Tells integrators that the subject type of a request body also accepts the aliases configured by EY.</summary>
public sealed class SubjectTypeSchemaContributor : IPostConfigureOptions<OpenApiOptions>
{
    /// <summary>The description of the schema.</summary>
    public const string Description =
        "Kind of subject: Company or Person. In request bodies Radar also accepts the aliases configured by EY "
        + "(GET /admin/subject-type-aliases), compared without case, diacritics, spaces or punctuation, and translates them; "
        + "responses always carry the canonical value.";

    /// <inheritdoc />
    public void PostConfigure(string? name, OpenApiOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.AddSchemaTransformer((schema, context, _) =>
        {
            if (context.JsonTypeInfo.Type == typeof(SubjectType))
            {
                schema.Description = Description;
            }

            return Task.CompletedTask;
        });
    }
}
