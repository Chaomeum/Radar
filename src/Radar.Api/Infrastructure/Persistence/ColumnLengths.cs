namespace Radar.Api.Infrastructure.Persistence;

/// <summary>Lengths of the text columns that receive values from the workers or from outside, to cut them before saving.</summary>
public static class ColumnLengths
{
    public const int ErrorCode = 50;
    public const int ErrorMessage = 2000;
    public const int Summary = 2000;
    public const int Description = 4000;
    public const int Url = 2000;
    public const int MatchedName = 500;
    public const int MatchedDocument = 100;
    public const int FindingType = 30;
    public const int RiskCategory = 50;
    public const int Severity = 10;
    public const int Criterion = 10;
    public const int Involvement = 20;
    public const int ClassifierVersion = 50;
    public const int EvidenceKind = 20;
    public const int BlobPath = 500;
    public const int ContentHash = 100;
    public const int LastError = 2000;

    /// <summary>The text cut to <paramref name="length"/> characters; null when it is null or blank.</summary>
    public static string? Cut(string? value, int length)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= length ? trimmed : trimmed[..length];
    }
}
