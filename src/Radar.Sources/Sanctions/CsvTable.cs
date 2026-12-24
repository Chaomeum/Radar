namespace Radar.Sources.Sanctions;

/// <summary>A downloaded CSV: its header index and rows.</summary>
/// <param name="Header">Position of each column, by name.</param>
/// <param name="Rows">Data rows.</param>
public sealed record CsvTable(IReadOnlyDictionary<string, int> Header, IReadOnlyList<string[]> Rows)
{
    /// <summary>The trimmed value of a column in a row, or an empty string.</summary>
    public string Cell(string[] row, string column)
    {
        ArgumentNullException.ThrowIfNull(row);
        return Header.TryGetValue(column, out var index) && index < row.Length ? row[index].Trim() : string.Empty;
    }
}
