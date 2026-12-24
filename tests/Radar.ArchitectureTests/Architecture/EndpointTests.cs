using System.Reflection;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;
using Radar.ArchitectureTests.Support;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>
/// Every endpoint is versioned under <c>api/v{version}</c>, names one authorization policy of Radar and, outside the administration of EY, acts for a tenant.
/// </summary>
public sealed class EndpointTests
{
    private const string VersionedRoute = "api/v{version:apiVersion}/";

    /// <summary>Controllers outside Radar.Api.Admin that do not act for a tenant, with the reason.</summary>
    private static readonly Dictionary<string, string> GlobalControllers = new(StringComparer.Ordinal)
    {
        ["RiskCategoriesController"] = "the taxonomy of risks is the same for every tenant",
    };

    private static readonly Type[] Controllers = Codebase.Api.GetTypes()
        .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(ControllerBase).IsAssignableFrom(type))
        .OrderBy(type => type.FullName, StringComparer.Ordinal)
        .ToArray();

    private static IEnumerable<(Type Controller, MethodInfo Action)> Actions() => Controllers.SelectMany(controller => controller
        .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Where(method => !method.IsSpecialName && method.GetCustomAttribute<NonActionAttribute>() is null)
        .Select(method => (controller, method)));

    private static bool IsAdmin(Type controller) => Codebase.Namespace("Radar.Api.Admin").IsMatch(controller.Namespace ?? "");

    [Fact]
    public void the_rules_see_the_controllers_and_their_actions()
    {
        Assert.NotEmpty(Controllers);
        Assert.Contains(Controllers, IsAdmin);
        Assert.Contains(Controllers, controller => !IsAdmin(controller));
        Assert.All(Controllers, controller => Assert.Contains(Actions(), action => action.Controller == controller));
    }

    [Fact]
    public void every_controller_is_an_api_controller_versioned_in_its_route()
    {
        var offenders = Controllers.Where(controller =>
            controller.GetCustomAttribute<ApiControllerAttribute>() is null
            || controller.GetCustomAttributes<ApiVersionAttribute>().Count() == 0
            || controller.GetCustomAttributes<RouteAttribute>(inherit: false).Count() != 1
            || !controller.GetCustomAttribute<RouteAttribute>(inherit: false)!.Template.StartsWith(VersionedRoute, StringComparison.Ordinal));

        Codebase.AssertNone(offenders.Select(controller => controller.Name), $"every controller has [ApiController], [ApiVersion] and one [Route] that starts with {VersionedRoute}");
    }

    [Fact]
    public void no_action_leaves_the_versioned_route_of_its_controller()
    {
        var offenders = Actions()
            .SelectMany(action => action.Action.GetCustomAttributes<HttpMethodAttribute>().Select(attribute => attribute.Template)
                .Concat(action.Action.GetCustomAttributes<RouteAttribute>().Select(attribute => attribute.Template))
                .Where(template => template is not null && (template.StartsWith('/') || template.StartsWith('~')))
                .Select(template => $"{action.Controller.Name}.{action.Action.Name}: {template}"));

        Codebase.AssertNone(offenders, "an action template that starts with / or ~ ignores the route of its controller and its version");
    }

    [Fact]
    public void every_action_names_a_policy_of_radar()
    {
        var policies = typeof(RadarPolicies).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral)
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToHashSet(StringComparer.Ordinal);

        var offenders = Actions().Where(action =>
        {
            var authorize = action.Action.GetCustomAttributes<AuthorizeAttribute>().Concat(action.Controller.GetCustomAttributes<AuthorizeAttribute>()).ToList();
            return authorize.Count == 0 || authorize.Any(attribute => attribute.Policy is null || !policies.Contains(attribute.Policy));
        });

        Codebase.AssertNone(offenders.Select(action => $"{action.Controller.Name}.{action.Action.Name}"), "every action has [Authorize] with a policy of RadarPolicies, on itself or on its controller");
    }

    [Fact]
    public void no_endpoint_is_anonymous()
    {
        var offenders = Controllers.Where(controller => controller.GetCustomAttribute<AllowAnonymousAttribute>() is not null).Select(controller => controller.Name)
            .Concat(Actions().Where(action => action.Action.GetCustomAttribute<AllowAnonymousAttribute>() is not null).Select(action => $"{action.Controller.Name}.{action.Action.Name}"));

        Codebase.AssertNone(offenders, "every endpoint requires an application of Radar; health checks are not controllers");
    }

    [Fact]
    public void the_controllers_of_the_consumers_act_for_a_tenant()
    {
        var offenders = Controllers
            .Where(controller => !IsAdmin(controller) && controller.GetCustomAttribute<TenantScopedAttribute>() is null)
            .Select(controller => controller.Name);

        Codebase.AssertOnlyKnown(offenders, GlobalControllers.Keys, "the controllers outside Radar.Api.Admin are [TenantScoped], so the global filter isolates their queries");
    }

    /// <summary>The actions an API key may call (ADR 0013). Opening one is a deliberate change: its data must already be limited to the application of the key.</summary>
    private static readonly string[] ApiKeyActions =
    [
        "EvidencesController.GetContentAsync",
        "ScreeningsController.CancelAsync",
        "ScreeningsController.CreateAsync",
        "ScreeningsController.GetAsync",
        "ScreeningsController.ListAsync",
        "ScreeningsController.GetResultsAsync",
        "TenantController.ReplaceSourcesAsync",
    ];

    [Fact]
    public void the_actions_open_to_api_keys_are_a_known_set()
    {
        var open = Actions()
            .Where(action => action.Action.GetCustomAttribute<ApiKeyAccessAttribute>() is not null)
            .Select(action => $"{action.Controller.Name}.{action.Action.Name}");

        Codebase.AssertOnlyKnown(open, ApiKeyActions, "an API key is denied on every action except these; opening another one needs review (ADR 0013)");
    }

    [Fact]
    public void the_administration_of_ey_does_not_act_for_a_tenant()
    {
        var offenders = Controllers
            .Where(controller => IsAdmin(controller) && (controller.GetCustomAttribute<TenantScopedAttribute>() is not null || Actions().Any(action => action.Controller == controller && action.Action.GetCustomAttribute<TenantScopedAttribute>() is not null)))
            .Select(controller => controller.Name);

        Codebase.AssertNone(offenders, "the controllers of Radar.Api.Admin manage every tenant and are not [TenantScoped]");
    }
}
