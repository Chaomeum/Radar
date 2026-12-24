using Radar.ArchitectureTests.Support;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>
/// The language policy (docs/glossary.md, "Language"): identifiers, comments, XML docs, log messages and the text the API returns are English. Spanish is allowed only in the
/// string literals of the files listed in SpanishLiteralsAllowed.txt, which must match Spanish third-party content.
/// </summary>
public sealed class LanguageTests
{
    /// <summary>Files whose literals may be Spanish (path, then the reason after #). The list only shrinks: an entry that no longer needs it fails the test.</summary>
    private static readonly Dictionary<string, string> AllowedLiterals = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Architecture", "SpanishLiteralsAllowed.txt"))
        .Select(line => line.Trim())
        .Where(line => line.Length > 0 && !line.StartsWith('#'))
        .Select(line => line.Split('#', 2))
        .ToDictionary(parts => parts[0].Trim(), parts => parts.Length > 1 ? parts[1].Trim() : "", StringComparer.Ordinal);

    [Fact]
    public void identifiers_comments_and_xml_docs_are_english()
    {
        var root = SourceFiles.RepositoryRoot();
        var offenders = new List<string>();
        foreach (var file in SourceFiles.InSource(root))
        {
            var lines = CSharpText.Parse(File.ReadAllText(file)).Code.Split('\n');
            for (var number = 0; number < lines.Length; number++)
            {
                var found = SpanishText.Find(lines[number]);
                if (found is not null)
                {
                    offenders.Add($"{SourceFiles.Relative(root, file)}:{number + 1} ({found})");
                }
            }
        }

        Codebase.AssertNone(offenders, "identifiers, comments and XML docs are English (see docs/glossary.md)");
    }

    [Fact]
    public void log_messages_are_english_everywhere()
    {
        var root = SourceFiles.RepositoryRoot();
        var offenders = SourceFiles.InSource(root)
            .SelectMany(file => CSharpText.Parse(File.ReadAllText(file)).Literals
                .Where(literal => literal.IsLogMessage && SpanishText.Find(literal.Text) is not null)
                .Select(literal => $"{SourceFiles.Relative(root, file)}:{literal.Line}"));

        Codebase.AssertNone(offenders, "log message templates are English, even in the files that may hold Spanish literals");
    }

    [Fact]
    public void string_literals_are_english_except_in_the_allow_list()
    {
        var root = SourceFiles.RepositoryRoot();
        var offenders = SourceFiles.InSource(root)
            .Where(file => CSharpText.Parse(File.ReadAllText(file)).Literals.Any(literal => SpanishText.Find(literal.Text) is not null))
            .Select(file => SourceFiles.Relative(root, file));

        Codebase.AssertOnlyKnown(offenders, AllowedLiterals.Keys, "problem details, error messages and every other literal are English; a literal that matches Spanish third-party content goes in SpanishLiteralsAllowed.txt with its reason");
        Codebase.AssertNone(AllowedLiterals.Where(entry => entry.Value.Length == 0).Select(entry => entry.Key), "every allow-list entry states its reason after #");
    }

    [Fact]
    public void the_committed_contracts_are_english()
    {
        var root = SourceFiles.RepositoryRoot();
        var offenders = Directory.EnumerateFiles(Path.Combine(root, "contracts"), "*.json", SearchOption.AllDirectories)
            .SelectMany(file => File.ReadLines(file).Select((line, index) => (File: file, Line: index + 1, Text: line)))
            .Where(entry => SpanishText.Find(entry.Text) is not null)
            .Select(entry => $"{SourceFiles.Relative(root, entry.File)}:{entry.Line}");

        Codebase.AssertNone(offenders, "the OpenAPI document and the message schemas hold English text only");
    }
}
