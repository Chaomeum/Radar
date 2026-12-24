using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>An alias to create or to replace.</summary>
public sealed class SubjectTypeAliasRequest
{
    /// <summary>The value integrators send (up to 100 characters), for example <c>Legal Entity</c>. It cannot normalize to Company or Person.</summary>
    public string? Alias { get; init; }

    /// <summary>What it stands for: <c>Company</c> or <c>Person</c>.</summary>
    public SubjectType? Type { get; init; }
}
