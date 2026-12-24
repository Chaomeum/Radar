using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Tenancy;
using Testcontainers.MsSql;
using FvMigrations = FvIntegrityAi.Chassis.Persistence.Migrations.MigrationStartup;

namespace Radar.IntegrationTests.Support;

/// <summary>A throwaway SQL Server (Docker) with the real Radar migrations applied, shared by the tests of a class.</summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{RadarDbContext.ConnectionName}"] = _container.GetConnectionString(),
        });
        using var host = builder.Build();
        FvMigrations.MigrateDatabase(host, RadarDbContext.ConnectionName, typeof(RadarDbContext).Assembly, RadarDbContext.Schema);
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    /// <summary>A new context scoped to a tenant, as one inside a request.</summary>
    public RadarDbContext NewContext(Guid tenantId, string tenantCode)
    {
        var context = new RequestContext();
        context.SetTenant(tenantId, tenantCode);
        return new RadarDbContext(
            new DbContextOptionsBuilder<RadarDbContext>().UseSqlServer(_container.GetConnectionString()).Options,
            context);
    }

    /// <summary>A service provider resolving a scoped context and request context, for the background services.</summary>
    public ServiceProvider NewServices()
    {
        var connection = _container.GetConnectionString();
        return new ServiceCollection()
            .AddScoped<RequestContext>()
            .AddScoped(provider => new RadarDbContext(
                new DbContextOptionsBuilder<RadarDbContext>().UseSqlServer(connection).Options,
                provider.GetRequiredService<RequestContext>()))
            .BuildServiceProvider();
    }

    /// <summary>A new context outside any request, so it carries no tenant.</summary>
    public RadarDbContext NewContext() => new(
        new DbContextOptionsBuilder<RadarDbContext>().UseSqlServer(_container.GetConnectionString()).Options,
        new RequestContext());
}
