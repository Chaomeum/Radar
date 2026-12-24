using System.Collections.ObjectModel;
using FvIntegrityAi.Chassis.Errors;

namespace Radar.Api.Infrastructure.Validation;

/// <summary>A request with one or more invalid fields: a 400 whose problem details carry the <c>errors</c> map, the same shape as a body that cannot be read.</summary>
public sealed class FieldValidationException : DomainException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="errors">The reasons of each invalid field; never empty.</param>
    public FieldValidationException(IReadOnlyDictionary<string, string[]> errors)
        : base(CommonError.InvalidField, Describe(errors))
    {
        Errors = new ReadOnlyDictionary<string, string[]>(errors.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal));
    }

    /// <summary>The reasons of each invalid field.</summary>
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    private static string Describe(IReadOnlyDictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (errors.Count == 1)
        {
            var (field, reasons) = errors.First();
            return $"Invalid '{field}': {reasons[0]}";
        }

        return $"The request is not valid: check {string.Join(", ", errors.Keys)}.";
    }
}
