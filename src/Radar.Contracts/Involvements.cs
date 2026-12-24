namespace Radar.Contracts;

/// <summary>Role of the subject in an adverse media article.</summary>
public static class Involvements
{
    public const string Accused = "Accused";
    public const string Investigated = "Investigated";
    public const string Sentenced = "Sentenced";
    public const string Victim = "Victim";
    public const string Mentioned = "Mentioned";

    public static IReadOnlyList<string> All { get; } = [Accused, Investigated, Sentenced, Victim, Mentioned];
}
