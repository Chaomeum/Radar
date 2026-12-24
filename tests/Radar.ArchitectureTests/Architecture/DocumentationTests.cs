using System.Text.RegularExpressions;
using Radar.ArchitectureTests.Support;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>Every public or internal type documents what it does, in an XML summary placed right above its declaration (and above its attributes).</summary>
public sealed partial class DocumentationTests
{
    [GeneratedRegex(@"^((?:\[[^\n]*\]\r?\n)*)(public|internal)\s+(?:(?:sealed|abstract|static|readonly|partial|file)\s+)*(?:class|record(?:\s+struct)?|interface|enum|struct)\s+(\w+)", RegexOptions.Multiline)]
    private static partial Regex TypeDeclaration();

    [Fact]
    public void every_type_has_an_xml_summary()
    {
        var root = SourceFiles.RepositoryRoot();
        var files = SourceFiles.InSource(root);
        var offenders = new List<string>();
        foreach (var file in files)
        {
            if (Path.GetFileNameWithoutExtension(file) == "Program") continue;
            var text = File.ReadAllText(file);
            foreach (Match type in TypeDeclaration().Matches(text))
            {
                var above = text[..type.Index].TrimEnd().Split('\n').LastOrDefault()?.Trim() ?? "";
                if (!above.EndsWith("</summary>", StringComparison.Ordinal) && !above.StartsWith("///", StringComparison.Ordinal))
                    offenders.Add($"{SourceFiles.Relative(root, file)}: {type.Groups[3].Value}");
            }
        }

        Assert.NotEmpty(files);
        Codebase.AssertNone(offenders, "every public or internal type has an XML summary right above its declaration and its attributes");
    }
}
