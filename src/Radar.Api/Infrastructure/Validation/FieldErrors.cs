namespace Radar.Api.Infrastructure.Validation;

/// <summary>Collects every invalid field of a request so the caller fixes them all in one round trip.</summary>
public sealed class FieldErrors
{
    private readonly SortedDictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    /// <summary>Whether no field has failed so far.</summary>
    public bool IsEmpty => _errors.Count == 0;

    /// <summary>Records that <paramref name="field"/> is invalid.</summary>
    /// <param name="field">The field, by its JSON path or header name.</param>
    /// <param name="reason">What is wrong with it.</param>
    public void Add(string field, string reason)
    {
        ArgumentException.ThrowIfNullOrEmpty(field);
        if (!_errors.TryGetValue(field, out var reasons))
        {
            _errors[field] = reasons = [];
        }

        reasons.Add(reason);
    }

    /// <summary>Throws a <see cref="FieldValidationException"/> when any field failed.</summary>
    public void ThrowIfAny()
    {
        if (_errors.Count == 0)
        {
            return;
        }

        var map = _errors.ToDictionary(entry => entry.Key, entry => entry.Value.ToArray(), StringComparer.Ordinal);
        throw new FieldValidationException(map);
    }
}
