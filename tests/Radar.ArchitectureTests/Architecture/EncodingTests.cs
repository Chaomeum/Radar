using System.Text.RegularExpressions;
using Radar.ArchitectureTests.Support;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>Text is UTF-8 end to end: a literal that was saved twice with the wrong encoding (mojibake) shows corrupted names to the consumers.</summary>
public sealed class EncodingTests
{
    // A UTF-8 lead byte read as Latin-1/Windows-1252 (for example the two characters that replace an accented vowel), or a byte-order mark inside a literal.
    private static readonly Regex Mojibake = new("[\u00C2\u00C3][\u0080-\u00BF\u00A0-\u00FF\u0152\u0153\u0160\u0161\u0178\u017D\u017E\u0192\u02C6\u02DC\u2013\u2014\u2018-\u201E\u2020-\u2022\u2026\u2030\u2039\u203A\u20AC\u2122]|\u00E2\u20AC|\u00EF\u00BB\u00BF", RegexOptions.Compiled);

    [Fact]
    public void the_source_code_has_no_corrupted_text()
    {
        var root = SourceFiles.RepositoryRoot();
        var offenders = SourceFiles.InSource(root)
            .SelectMany(file => File.ReadLines(file).Select((line, index) => (file, line, number: index + 1)))
            .Where(entry => Mojibake.IsMatch(entry.line))
            .Select(entry => $"{SourceFiles.Relative(root, entry.file)}:{entry.number}");

        Codebase.AssertNone(offenders, "these lines hold text saved with the wrong encoding; write the characters as UTF-8 or as \\u escapes");
    }

    [Fact]
    public void the_catalog_of_sources_has_no_corrupted_text()
    {
        var offenders = MigrationScripts.Names.Where(name => Mojibake.IsMatch(MigrationScripts.Read(name)));

        Codebase.AssertNone(offenders, "these migration scripts hold text saved with the wrong encoding");
    }
}
