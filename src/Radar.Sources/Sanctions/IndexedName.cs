using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Sanctions;

/// <summary>A name of an entry (primary or alias) and its normalized form.</summary>
/// <param name="Original">The name as it appears in the list.</param>
/// <param name="Normalized">The normalized name.</param>
/// <param name="IsAlias">Whether it is an alias.</param>
public sealed record IndexedName(string Original, NormalizedName Normalized, bool IsAlias);
