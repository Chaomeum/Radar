namespace Radar.Api.Domain.Screening;

/// <summary>
/// The class of a search in the outbox (ADR 0011, step 2). With the priority policy the relay serves the interactive class
/// first and keeps a share of each batch for the bulk class. Stored as a number; a lower value goes first.
/// </summary>
public enum SearchPriority : byte
{
    /// <summary>A screening created on its own, through the API or the portal. Also the value of the rows written before.</summary>
    Interactive = 0,

    /// <summary>A screening of a supplier batch or of a monitoring run.</summary>
    Bulk = 1,
}
