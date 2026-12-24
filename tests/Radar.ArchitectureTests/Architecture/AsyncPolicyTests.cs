using Radar.ArchitectureTests.Support;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>
/// The async policy (docs/adr/0005-politica-de-configureawait.md): the hosts have no synchronisation context, so the code
/// does not call <c>ConfigureAwait(false)</c>. CA2007 is switched off in .editorconfig for the same reason.
/// </summary>
public sealed class AsyncPolicyTests
{
    [Fact]
    public void source_code_does_not_call_configure_await()
    {
        var root = SourceFiles.RepositoryRoot();
        var offenders = SourceFiles.InSource(root)
            .SelectMany(file => File.ReadLines(file).Select((line, index) => (File: file, Line: index + 1, Text: line)))
            .Where(entry => entry.Text.Contains("ConfigureAwait(", StringComparison.Ordinal))
            .Select(entry => $"{SourceFiles.Relative(root, entry.File)}:{entry.Line}");

        Codebase.AssertNone(offenders, "ConfigureAwait is not used in the hosts or in the libraries they load (docs/adr/0005-politica-de-configureawait.md)");
    }

    [Fact]
    public void the_editor_config_switches_off_the_configure_await_analyzer()
    {
        var editorConfig = File.ReadAllText(Path.Combine(SourceFiles.RepositoryRoot(), ".editorconfig"));

        Assert.Contains("dotnet_diagnostic.CA2007.severity = none", editorConfig, StringComparison.Ordinal);
    }
}
