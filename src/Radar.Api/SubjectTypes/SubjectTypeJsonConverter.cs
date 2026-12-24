using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Contracts;

namespace Radar.Api.SubjectTypes;

/// <summary>
/// Reads the subject type of a request body: Company and Person in any case, a configured alias, or a number as the
/// default enum converter does. Anything else is a <see cref="JsonException"/>, which MVC answers as a 400. Writes the canonical name.
/// </summary>
public sealed class SubjectTypeJsonConverter(SubjectTypeAliasSnapshot aliases) : JsonConverter<SubjectType>
{
    /// <summary>The message of the failure for an unknown value; <c>InvalidRequestResponse</c> shows it for the field.</summary>
    public const string UnknownValueMessage = "Use Company, Person or one of the configured aliases (GET /admin/subject-type-aliases).";

    /// <inheritdoc />
    public override SubjectType Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var number))
        {
            return (SubjectType)number;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            var text = reader.GetString()!;
            if (Enum.TryParse<SubjectType>(text, ignoreCase: true, out var type))
            {
                return type;
            }

            if (aliases.TryResolve(text, out var alias))
            {
                return alias;
            }
        }

        throw new JsonException(UnknownValueMessage);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, SubjectType value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToString());
    }
}
