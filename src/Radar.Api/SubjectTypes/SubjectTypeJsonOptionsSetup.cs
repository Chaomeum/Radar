using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Radar.Api.SubjectTypes;

/// <summary>Puts <see cref="SubjectTypeJsonConverter"/> first in the MVC JSON options, ahead of the string-enum converter, so request bodies accept the aliases.</summary>
public sealed class SubjectTypeJsonOptionsSetup(SubjectTypeAliasSnapshot aliases) : IConfigureOptions<JsonOptions>
{
    /// <inheritdoc />
    public void Configure(JsonOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.JsonSerializerOptions.Converters.Insert(0, new SubjectTypeJsonConverter(aliases));
    }
}
