using FvIntegrityAi.Chassis.Errors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Radar.Api.SubjectTypes;

namespace Radar.Api.Infrastructure.Validation;

/// <summary>
/// The 400 of a body that cannot be read (bad JSON, a value of the wrong type such as <c>"type": "Animal"</c>), in the shape
/// of the errors of the chassis (<c>code</c> and <c>traceId</c>) instead of the default of MVC, which names the .NET types and
/// the parameter of the action. <c>errors</c> lists the fields by their JSON path.
/// </summary>
internal static class InvalidRequestResponse
{
    /// <summary>The field of <c>errors</c> for the body as a whole.</summary>
    public const string BodyField = "body";

    private const string InvalidJson = "The body is not valid JSON.";
    private const string InvalidValue = "The value is not valid or does not have the expected format.";
    private const string MissingBody = "Send the request body as JSON.";

    /// <summary>The factory of <see cref="ApiBehaviorOptions.InvalidModelStateResponseFactory"/>.</summary>
    public static IActionResult Create(ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var errors = Errors(context);
        var fields = string.Join(", ", errors.Keys);
        var problem = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>().CreateProblemDetails(
            context.HttpContext,
            statusCode: StatusCodes.Status400BadRequest,
            title: CommonError.BadRequest.Code,
            detail: $"The request is not valid: check {fields}.");
        problem.Extensions["code"] = CommonError.BadRequest.Code;
        problem.Extensions["errors"] = errors;
        return new ProblemResult(problem);
    }

    internal static SortedDictionary<string, string[]> Errors(ActionContext context)
    {
        var bodyParameters = context.ActionDescriptor.Parameters
            .Where(parameter => parameter.BindingInfo?.BindingSource == BindingSource.Body)
            .Select(parameter => parameter.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var errors = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
        var bodyMissing = false;
        foreach (var (key, entry) in context.ModelState)
        {
            if (entry.Errors.Count == 0)
            {
                continue;
            }

            if (bodyParameters.Contains(key) || key.Length == 0)
            {
                // MVC adds "The request field is required." when the body could not be read: the real cause is the other errors.
                bodyMissing = true;
                continue;
            }

            var (field, message) = key switch
            {
                "$" => (BodyField, InvalidJson),
                _ when key.StartsWith("$.", StringComparison.Ordinal) => (key[2..], ValueMessage(entry)),
                _ when key.StartsWith("$[", StringComparison.Ordinal) => (key[1..], ValueMessage(entry)),
                _ => (CamelCase(key), InvalidValue),
            };
            errors[field] = [message];
        }

        if (errors.Count == 0 && bodyMissing)
        {
            errors[BodyField] = [MissingBody];
        }

        return errors;
    }

    /// <summary>The generic message, or the one of the subject type converter, which says what is accepted.</summary>
    private static string ValueMessage(ModelStateEntry entry) =>
        entry.Errors.Any(error => Mentions(error.ErrorMessage) || Mentions(error.Exception?.Message) || Mentions(error.Exception?.InnerException?.Message))
            ? SubjectTypeJsonConverter.UnknownValueMessage
            : InvalidValue;

    private static bool Mentions(string? text) =>
        text?.Contains(SubjectTypeJsonConverter.UnknownValueMessage, StringComparison.Ordinal) == true;

    private static string CamelCase(string key) => string.Join(
        '.',
        key.Split('.').Select(segment => segment.Length == 0 ? segment : char.ToLowerInvariant(segment[0]) + segment[1..]));

    /// <summary>
    /// Writes through the problem details service, as the chassis does: an <see cref="ObjectResult"/> would take the
    /// <c>application/json</c> of the <c>[Produces]</c> of the controller instead of <c>application/problem+json</c>.
    /// </summary>
    private sealed class ProblemResult(ProblemDetails problem) : IActionResult
    {
        public async Task ExecuteResultAsync(ActionContext context)
        {
            var http = context.HttpContext;
            http.Response.StatusCode = problem.Status ?? StatusCodes.Status400BadRequest;
            var problems = http.RequestServices.GetRequiredService<IProblemDetailsService>();
            await problems.WriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem });
        }
    }
}
