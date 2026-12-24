namespace Radar.Api.Domain.Monitoring;

/// <summary>What changed for a supplier between its previous screening and the one of a monitoring run.</summary>
public enum SupplierChangeKind
{
    /// <summary>The screening of the run has not been compared yet.</summary>
    Pending,

    /// <summary>The supplier had no completed screening before: there is nothing to compare with.</summary>
    Baseline,

    /// <summary>The supplier had no findings and now has some.</summary>
    NewFindings,

    /// <summary>The supplier already had findings and some appeared, disappeared or became more severe.</summary>
    Changed,

    /// <summary>The findings are the same.</summary>
    Unchanged,

    /// <summary>The screening could not be requested or did not end with results.</summary>
    Failed,
}
