using Microsoft.EntityFrameworkCore;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Contracts;

namespace Radar.IntegrationTests.Support;

/// <summary>Writes the minimum rows of a screening in flight, with one running search per source requested.</summary>
public static class ScreeningSeed
{
    public static async Task<SeededScreening> RunningAsync(RadarDbContext db, params string[] sourceCodes)
    {
        var now = DateTimeOffset.UtcNow;
        var unique = Guid.NewGuid().ToString("N")[..12];
        var tenant = new Tenant { Id = Guid.CreateVersion7(), Code = $"t{unique}", Name = "Tenant", CreatedAt = now, UpdatedAt = now };
        var application = new ClientApplication { Id = Guid.CreateVersion7(), Code = $"a{unique}", Name = "App", CreatedAt = now, UpdatedAt = now };
        var subject = new Subject
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenant.Id,
            SubjectType = SubjectType.Company,
            Country = "PE",
            TaxId = "20123456789",
            FullName = "ACME SAC",
            NormalizedName = "ACME SAC",
            SubjectKey = unique,
            CreatedAt = now,
        };
        var screening = new ScreeningRequest
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenant.Id,
            ApplicationId = application.Id,
            RequestHash = unique,
            Status = ScreeningStatus.Running,
            RequestedAt = now,
        };
        var link = new ScreeningSubject
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenant.Id,
            ScreeningRequestId = screening.Id,
            SubjectId = subject.Id,
            Role = ScreeningSubject.MainRole,
        };

        db.AddRange(tenant, application, subject, screening, link);
        await db.SaveChangesAsync();

        var searches = new Dictionary<string, SeededSearch>();
        foreach (var code in sourceCodes)
        {
            var source = await db.Sources.SingleAsync(candidate => candidate.Code == code);
            var search = new SourceSearch
            {
                Id = Guid.CreateVersion7(),
                TenantId = tenant.Id,
                ScreeningRequestId = screening.Id,
                ScreeningSubjectId = link.Id,
                SubjectId = subject.Id,
                SourceId = source.Id,
                SourceResultId = Guid.CreateVersion7(),
                Status = SearchStatus.Running,
                CreatedAt = now,
            };
            db.SourceSearches.Add(search);
            searches[code] = new SeededSearch(search.Id, search.SourceResultId!.Value);
        }

        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return new SeededScreening(screening.Id, tenant.Id, application.Id, tenant.Code, searches);
    }
}
