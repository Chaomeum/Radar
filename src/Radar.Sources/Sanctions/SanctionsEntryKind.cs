namespace Radar.Sources.Sanctions;

/// <summary>What a list entry is; people are screened only against individuals and companies only against entities.</summary>
public enum SanctionsEntryKind
{
    Individual,
    Entity,
    Vessel,
    Aircraft,
}
