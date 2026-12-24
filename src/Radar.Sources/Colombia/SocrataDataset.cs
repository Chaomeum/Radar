namespace Radar.Sources.Colombia;

/// <summary>A Socrata (datos.gov.co) dataset that lists sanctioned or disqualified persons and companies.</summary>
/// <param name="Code">Source code in the catalog.</param>
/// <param name="ListName">Human name used in summaries and the evidence.</param>
/// <param name="Resource">Socrata dataset id.</param>
/// <param name="NameFields">Columns that, joined, make the name of the sanctioned party.</param>
/// <param name="DocumentField">Column with the document number, when it exists.</param>
/// <param name="DocumentSearchable">Whether the document column can be filtered with <c>like</c> (false when it carries separators).</param>
/// <param name="DateField">Column with the date of the act.</param>
/// <param name="ReferenceField">Column with the resolution or process number.</param>
/// <param name="AmountField">Column with the fine, when there is one.</param>
/// <param name="Details">Extra columns shown to the analyst, as (label, column).</param>
/// <param name="Registry">Whether the dataset is a public registry (not a sanctions list): a match is informational, never High.</param>
/// <param name="FindingType">Type of the finding raised by a match.</param>
/// <param name="RiskCategory">Risk category of the finding raised by a match.</param>
public sealed record SocrataDataset(
    string Code,
    string ListName,
    string Resource,
    IReadOnlyList<string> NameFields,
    string? DocumentField,
    bool DocumentSearchable,
    string? DateField,
    string? ReferenceField,
    string? AmountField,
    IReadOnlyList<(string Label, string Column)> Details,
    bool Registry = false,
    string FindingType = "Sanction",
    string RiskCategory = "SanctionsLists")
{
    public string DefaultEndpoint => $"https://www.datos.gov.co/resource/{Resource}.json";

    public string DefaultDetailsUrl => $"https://www.datos.gov.co/d/{Resource}";
}
