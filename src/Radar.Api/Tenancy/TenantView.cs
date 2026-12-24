using FvIntegrityAi.Chassis.Errors;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Catalog;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Tenancy;

/// <summary>The current tenant and the application that calls on its behalf.</summary>
/// <param name="Code">Code of the tenant.</param>
/// <param name="Name">Name of the tenant.</param>
/// <param name="Application">Code of the calling application.</param>
/// <param name="ApplicationName">Name of the calling application.</param>
/// <param name="Sources">Codes of the sources the tenant chose for this application.</param>
public sealed record TenantView(string Code, string Name, string Application, string ApplicationName, IReadOnlyList<string> Sources);
