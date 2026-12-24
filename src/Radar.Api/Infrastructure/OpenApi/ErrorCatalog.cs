using System.Reflection;
using System.Text;
using FvIntegrityAi.Chassis.Errors;

namespace Radar.Api.Infrastructure.OpenApi;

/// <summary>The business error codes of the API (<see cref="RadarErrors"/>) with their HTTP status, read by reflection so the contract never lists a stale one.</summary>
public static class ErrorCatalog
{
    /// <summary>Every error code of <see cref="RadarErrors"/>, ordered by status and code.</summary>
    /// <returns>The codes with their HTTP status.</returns>
    public static IReadOnlyList<(string Code, int Status)> All() =>
    [
        .. typeof(RadarErrors)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(ErrorCode))
            .Select(field => (ErrorCode)field.GetValue(null)!)
            .Select(error => (error.Code, (int)error.HttpStatus))
            .OrderBy(error => error.Item2)
            .ThenBy(error => error.Code, StringComparer.Ordinal),
    ];

    /// <summary>Markdown for the description of the API: the shape of an error and the table of codes.</summary>
    /// <returns>The markdown text.</returns>
    public static string Describe()
    {
        var text = new StringBuilder();
        text.Append("\n\n## Errors\n\n")
            .Append("Errors are `application/problem+json` (RFC 9457): `type` is the URL of the HTTP category, `title` and `status` ")
            .Append("describe the error, `detail` explains it, `instance` is the request path, and `code` and `traceId` identify the case. ")
            .Append("Program against `code`, not against `detail`.\n\n")
            .Append("| HTTP | `code` |\n| --- | --- |\n");
        foreach (var (code, status) in All())
        {
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"| {status} | `{code}` |\n");
        }

        return text.ToString();
    }
}
