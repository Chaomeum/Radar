namespace Radar.ArchitectureTests.Support;

/// <summary>The C# files of the service, read from the repository the tests run in.</summary>
internal static class SourceFiles
{
    /// <summary>The folder of Radar.slnx, found by walking up from the test binaries.</summary>
    public static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Radar.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException($"Radar.slnx was not found above {AppContext.BaseDirectory}");
    }

    /// <summary>Every C# file under src, without bin and obj.</summary>
    public static IReadOnlyList<string> InSource(string root) => Directory
        .EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
        .Where(file => !Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
        .Order(StringComparer.Ordinal)
        .ToList();

    /// <summary>The path of a file relative to the repository, with forward slashes, as the lists of known files write it.</summary>
    public static string Relative(string root, string file) => Path.GetRelativePath(root, file).Replace('\\', '/');
}
