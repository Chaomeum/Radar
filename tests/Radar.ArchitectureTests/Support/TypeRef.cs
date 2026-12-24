namespace Radar.ArchitectureTests.Support;

/// <summary>A type of Radar by project and full name: both hosts declare <c>Program</c> in the global namespace.</summary>
internal sealed record TypeRef(string Project, string Name)
{
    /// <summary>True when the type is inside any of the namespaces or under them.</summary>
    public bool IsIn(params string[] namespaces) => namespaces.Any(ns => Codebase.Namespace(ns).IsMatch(Codebase.NamespaceOf(Name)));

    public override string ToString() => $"{Project}: {Name}";
}
