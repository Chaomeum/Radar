using System.Text.RegularExpressions;
using Radar.ArchitectureTests.Support;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>One class, record, interface or enum per source file, named like the file, in a file-scoped namespace.</summary>
public sealed partial class FileLayoutTests
{
    /// <summary>
    /// Files that still group small related types (FileLayoutKnown.txt, relative to the repository root): a file split in one type per file leaves the list, and a new file
    /// with several types fails.
    /// </summary>
    private static readonly string[] KnownViolations = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Architecture", "FileLayoutKnown.txt"))
        .Select(line => line.Trim())
        .Where(line => line.Length > 0 && !line.StartsWith('#'))
        .ToArray();

    [GeneratedRegex(@"^(public|internal)\s+(?:(?:sealed|abstract|static|readonly|partial|file)\s+)*(?:class|record(?:\s+struct)?|interface|enum|struct)\s+(\w+)", RegexOptions.Multiline)]
    private static partial Regex TopLevelType();

    [GeneratedRegex(@"^namespace\s+[\w.]+;", RegexOptions.Multiline)]
    private static partial Regex FileScopedNamespace();

    [Fact]
    public void each_file_declares_one_type_named_like_the_file()
    {
        var root = SourceFiles.RepositoryRoot();
        var files = SourceFiles.InSource(root).Where(file => Path.GetFileNameWithoutExtension(file) != "Program").ToList();

        var offenders = files
            .Select(file => (File: file, Types: TopLevelType().Matches(File.ReadAllText(file)).Select(match => match.Groups[2].Value).ToList()))
            .Where(x => x.Types.Count != 1 || x.Types[0] != Path.GetFileNameWithoutExtension(x.File))
            .Select(x => SourceFiles.Relative(root, x.File));

        Assert.NotEmpty(files);
        Codebase.AssertOnlyKnown(offenders, KnownViolations, "one type per file, named like the file");
    }

    [Fact]
    public void every_file_uses_a_file_scoped_namespace()
    {
        var root = SourceFiles.RepositoryRoot();
        var offenders = SourceFiles.InSource(root)
            .Where(file => Path.GetFileNameWithoutExtension(file) != "Program" && !FileScopedNamespace().IsMatch(File.ReadAllText(file)))
            .Select(file => SourceFiles.Relative(root, file));

        Codebase.AssertNone(offenders, "every file declares its namespace with namespace X;");
    }
}
