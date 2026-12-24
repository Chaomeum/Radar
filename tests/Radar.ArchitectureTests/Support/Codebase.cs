using System.Reflection;
using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using Assembly = System.Reflection.Assembly;

namespace Radar.ArchitectureTests.Support;

/// <summary>Entry point of the ArchUnit rules: the compiled code of the five projects, loaded once, the groups of infrastructure and the shared assertions.</summary>
internal static class Codebase
{
    public static readonly Assembly Contracts = typeof(global::Radar.Contracts.TaxIds).Assembly;

    public static readonly Assembly Sources = typeof(global::Radar.Sources.SourceScraperRegistry).Assembly;

    public static readonly Assembly Execution = typeof(global::Radar.Execution.SearchExecutor).Assembly;

    public static readonly Assembly Api = typeof(global::Radar.Api.RadarErrors).Assembly;

    /// <summary>Loaded by name: every type of the worker is internal.</summary>
    public static readonly Assembly Worker = Assembly.Load("Radar.Worker");

    public static readonly Assembly[] Projects = [Contracts, Sources, Execution, Api, Worker];

    /// <summary>
    /// The chassis packages the projects use. A rule that names a chassis namespace sees it only if its assembly is in the model; without them such a rule passes by looking at
    /// nothing (<see cref="Architecture.ModelTests"/> proves they are loaded).
    /// </summary>
    public static readonly Assembly[] Chassis = Directory.GetFiles(AppContext.BaseDirectory, "FvIntegrityAi.Chassis.*.dll")
        .Select(path => Assembly.Load(AssemblyName.GetAssemblyName(path)))
        .ToArray();

    /// <summary>SQL Server, through Entity Framework or the chassis: only the API owns the database.</summary>
    public static readonly string[] Database = ["Microsoft.EntityFrameworkCore", "Microsoft.Data.SqlClient", "FvIntegrityAi.Chassis.Persistence"];

    public const string Kafka = "Confluent.Kafka";

    public const string Blobs = "Azure.Storage.Blobs";

    public const string Browser = "Microsoft.Playwright";

    public const string AspNetCore = "Microsoft.AspNetCore";

    /// <summary>The projects, the chassis and the framework assemblies the rules talk about (a dependency on an assembly that is not loaded is invisible to a rule).</summary>
    public static readonly ArchUnitNET.Domain.Architecture Model = new ArchLoader().LoadAssemblies(
        new Assembly[]
        {
            typeof(object).Assembly,
            typeof(Microsoft.EntityFrameworkCore.DbContext).Assembly,
            typeof(Microsoft.EntityFrameworkCore.SqlServerDbContextOptionsExtensions).Assembly,
            typeof(Microsoft.Data.SqlClient.SqlConnection).Assembly,
            typeof(Confluent.Kafka.IProducer<,>).Assembly,
            typeof(Azure.Storage.Blobs.BlobServiceClient).Assembly,
            typeof(Microsoft.Playwright.IBrowser).Assembly,
            typeof(Microsoft.AspNetCore.Mvc.ControllerBase).Assembly,
            typeof(Microsoft.AspNetCore.Http.HttpContext).Assembly,
            typeof(Microsoft.AspNetCore.Builder.WebApplication).Assembly,
        }
        .Concat(Projects)
        .Concat(Chassis)
        .Distinct()
        .ToArray()).Build();

    private static readonly HashSet<string> ProjectNames = Projects.Select(NameOf).ToHashSet(StringComparer.Ordinal);

    public static string NameOf(Assembly assembly) => assembly.GetName().Name!;

    /// <summary>The simple name of the assembly of a type of the model.</summary>
    public static string AssemblyOf(IType type) => type.Assembly?.Name.Split(',')[0] ?? "";

    /// <summary>
    /// The top-level type a type belongs to: state machines of async methods, closures and lambdas are nested types the compiler generates, and what they use counts as used by
    /// the type that declares them.
    /// </summary>
    public static string Owner(IType type)
    {
        var name = type.FullName;
        var nested = name.IndexOfAny(['+', '/']);
        return nested < 0 ? name : name[..nested];
    }

    /// <summary>The namespace of a full type name; the global namespace is empty.</summary>
    public static string NamespaceOf(string fullName)
    {
        var dot = fullName.LastIndexOf('.');
        return dot < 0 ? "" : fullName[..dot];
    }

    /// <summary>Regular expression for a namespace and everything under it.</summary>
    public static Regex Namespace(string ns) => new($"^{Regex.Escape(ns)}(\\..*)?$");

    /// <summary>The types of the model compiled into an assembly, the generated ones included.</summary>
    public static IEnumerable<IType> TypesOf(Assembly assembly)
    {
        var name = NameOf(assembly);
        return Model.Types.Where(type => AssemblyOf(type) == name);
    }

    /// <summary>The types of Radar (as their owner) that depend on any type inside the namespaces.</summary>
    public static IReadOnlyList<TypeRef> UsersOf(params string[] namespaces)
    {
        var targets = namespaces.Select(Namespace).ToList();
        return Model.Types
            .Where(type => ProjectNames.Contains(AssemblyOf(type)))
            .Where(type => TargetsOf(type).Any(used => targets.Any(target => target.IsMatch(NamespaceOf(used)))))
            .Select(type => new TypeRef(AssemblyOf(type), Owner(type)))
            .Distinct()
            .OrderBy(type => type.ToString(), StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// The types a type of the model really uses. Generic parameters are placeholders, not dependencies, and ArchUnitNET can attribute one to an unrelated method with the same
    /// signature (the <c>T</c> of <c>JsonSerializer.Serialize&lt;T&gt;</c> showed up as the one of a Playwright helper).
    /// </summary>
    private static IEnumerable<IType> TargetsOf(IType type) => type.Dependencies.Select(dependency => dependency.Target).Where(target => target is not GenericParameter);

    private static string NamespaceOf(IType type) => type.Namespace?.FullName ?? "";

    /// <summary>Asserts, on the compiled code (method bodies included), that no type of a project depends on a type of the forbidden projects.</summary>
    public static void AssertNoDependency(Assembly project, params Assembly[] forbidden)
    {
        var names = forbidden.Select(NameOf).ToHashSet(StringComparer.Ordinal);
        var offenders = TypesOf(project)
            .SelectMany(type => TargetsOf(type)
                .Where(target => names.Contains(AssemblyOf(target)))
                .Select(target => $"{Owner(type)} -> {target.FullName}"))
            .Distinct()
            .Order(StringComparer.Ordinal);
        AssertNone(offenders, $"{NameOf(project)} must not depend on {string.Join(", ", names.Order(StringComparer.Ordinal))}");
    }

    public static void AssertNone(IEnumerable<string> offenders, string because)
    {
        var found = offenders.ToList();
        Assert.True(found.Count == 0, $"{because}. Offenders: {string.Join(", ", found)}");
    }

    /// <summary>
    /// The rules that are not met yet are listed explicitly: a new offender fails the rule, and so does an entry that no longer offends, so each list can only shrink.
    /// </summary>
    public static void AssertOnlyKnown(IEnumerable<string> offenders, IReadOnlyCollection<string> known, string because)
    {
        var found = offenders.ToHashSet(StringComparer.Ordinal);
        var added = found.Except(known).Order(StringComparer.Ordinal).ToList();
        var fixedAlready = known.Except(found).Order(StringComparer.Ordinal).ToList();
        Assert.True(added.Count == 0, $"{because}. New offenders: {string.Join(", ", added)}");
        Assert.True(fixedAlready.Count == 0, $"these known violations no longer happen, remove them from the list: {string.Join(", ", fixedAlready)}");
    }
}
