using FvIntegrityAi.Chassis.Errors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Domain.Suppliers;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;

namespace Radar.Api.Suppliers;

/// <summary>
/// Screens suppliers of the portfolio through <see cref="ScreeningService"/>, so the sources, limits, outbox and idempotency are the
/// ones of any other screening, and keeps the summary of the latest screening in the supplier. Its searches are of the
/// <see cref="SearchPriority.Bulk"/> class, whether a person launched the batch or a monitoring run did.
/// </summary>
public sealed class SupplierScreeningService(RadarDbContext db, ScreeningService screenings, IOptions<SupplierOptions> options, TimeProvider clock)
{
    /// <summary>Longest <c>Idempotency-Key</c> accepted: the id of each supplier is appended to it.</summary>
    public const int MaxIdempotencyKeyLength = 60;

    /// <summary>Creates one screening per supplier.</summary>
    /// <param name="request">The suppliers (or all) and the sources.</param>
    /// <param name="idempotencyKey">Optional key; retrying with it returns the screenings already created.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <param name="origin">What starts them: <see cref="ScreeningOrigin.Automatic"/> for scheduled monitoring.</param>
    public async Task<ScreenSuppliersResponse> ScreenAsync(ScreenSuppliersRequest? request, string? idempotencyKey, CancellationToken cancellationToken, ScreeningOrigin origin = ScreeningOrigin.Manual)
    {
        if (request is null || (request.All == (request.SupplierIds is { Count: > 0 })))
        {
            throw CommonExceptions.InvalidField("body", "Send either supplierIds or all=true, not both and not neither.");
        }

        if (idempotencyKey is { Length: > MaxIdempotencyKeyLength })
        {
            throw CommonExceptions.InvalidField("Idempotency-Key", $"For suppliers it can have up to {MaxIdempotencyKeyLength} characters.");
        }

        var limit = options.Value.MaxScreeningsPerRequest;
        List<Supplier> suppliers;
        if (request.All)
        {
            suppliers = await db.Suppliers.AsNoTracking().Where(supplier => supplier.Status == SupplierStatus.Active).OrderBy(supplier => supplier.NormalizedName).Take(limit + 1).ToListAsync(cancellationToken);
        }
        else
        {
            var ids = request.SupplierIds!.Distinct().ToList();
            if (ids.Count > limit)
            {
                throw TooMany(limit);
            }

            suppliers = await db.Suppliers.AsNoTracking().Where(supplier => ids.Contains(supplier.Id)).ToListAsync(cancellationToken);
            var missing = ids.Except(suppliers.Select(supplier => supplier.Id)).ToList();
            if (missing.Count > 0)
            {
                throw new DomainException(RadarErrors.SupplierNotFound, $"Suppliers not found: {string.Join(", ", missing)}.");
            }
        }

        var skipped = suppliers.Where(supplier => supplier.Status != SupplierStatus.Active).Select(supplier => supplier.Id).ToList();
        var active = suppliers.Where(supplier => supplier.Status == SupplierStatus.Active).ToList();
        if (active.Count > limit)
        {
            throw TooMany(limit);
        }

        var links = new List<SupplierScreeningLink>();
        var failures = new List<SupplierScreeningFailure>();
        DomainException? first = null;
        foreach (var supplier in active)
        {
            try
            {
                var key = idempotencyKey is null ? null : $"{idempotencyKey}:{supplier.Id:N}";
                var creation = await screenings.CreateAsync(
                    new CreateScreeningRequest
                    {
                        ExternalReference = ReferenceFor(supplier.Id),
                        Sources = request.Sources,
                        Refresh = request.Refresh,
                        Subject = new ScreeningSubjectInput { Name = supplier.Name, Type = supplier.SupplierType, Country = supplier.Country, TaxId = supplier.TaxId },
                    },
                    key,
                    cancellationToken,
                    origin,
                    SearchPriority.Bulk);
                links.Add(new SupplierScreeningLink(supplier.Id, creation.Id, creation.Replayed));
            }
            catch (DomainException exception)
            {
                first ??= exception;
                failures.Add(new SupplierScreeningFailure(supplier.Id, exception.Error.Code, exception.Message));
            }
        }

        if (links.Count == 0 && first is not null)
        {
            throw first;
        }

        await RecordAsync(links, cancellationToken);
        return new ScreenSuppliersResponse(links.Count, links, failures, skipped);
    }

    private async Task RecordAsync(List<SupplierScreeningLink> links, CancellationToken cancellationToken)
    {
        if (links.Count == 0)
        {
            return;
        }

        db.ChangeTracker.Clear();
        var now = clock.GetUtcNow();
        var ids = links.Select(link => link.SupplierId).ToList();
        var suppliers = (await db.Suppliers.Where(supplier => ids.Contains(supplier.Id)).ToListAsync(cancellationToken)).ToDictionary(supplier => supplier.Id);
        var screeningIds = links.Select(link => link.ScreeningId).ToList();
        var statuses = await db.ScreeningRequests.AsNoTracking()
            .Where(screening => screeningIds.Contains(screening.Id))
            .Select(screening => new { screening.Id, screening.Status, screening.RequestedAt })
            .ToDictionaryAsync(screening => screening.Id, cancellationToken);

        foreach (var link in links)
        {
            if (!suppliers.TryGetValue(link.SupplierId, out var supplier) || !statuses.TryGetValue(link.ScreeningId, out var screening))
            {
                continue;
            }

            supplier.LastScreeningId = link.ScreeningId;
            supplier.LastScreeningStatus = screening.Status;
            supplier.LastScreenedAt = screening.RequestedAt;
            supplier.LastRiskLevel = null;
            supplier.LastMatchCount = null;
            supplier.UpdatedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var link in links)
        {
            if (statuses.TryGetValue(link.ScreeningId, out var screening) && screening.Status is ScreeningStatus.Completed or ScreeningStatus.CompletedWithErrors)
            {
                await SupplierSummary.ApplyAsync(db, link.ScreeningId, screening.Status, now, cancellationToken);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The external reference that ties a screening to its supplier.</summary>
    /// <param name="supplierId">The supplier.</param>
    public static string ReferenceFor(Guid supplierId) => $"supplier:{supplierId}";

    private static DomainException TooMany(int limit) =>
        new(RadarErrors.SupplierScreeningLimitExceeded, $"A request can screen up to {limit} suppliers; send them in smaller batches.");
}
