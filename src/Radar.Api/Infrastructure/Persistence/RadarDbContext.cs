using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Radar.Api.Domain.Monitoring;
using Radar.Api.Domain.Screening;
using Radar.Api.Domain.Suppliers;
using Radar.Api.Tenancy;
using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>
/// The <c>radar</c> database: one for every tenant and source. The rows of a tenant are isolated by a global filter
/// on <c>tenant_id</c> with the tenant of the request; background services read with <c>IgnoreQueryFilters</c>.
/// The schema is created by the SQL migrations, never by EF.
/// </summary>
public sealed class RadarDbContext(DbContextOptions<RadarDbContext> options, RequestContext requestContext) : DbContext(options)
{
    public const string Schema = "radar";
    public const string ConnectionName = "Radar";

    public DbSet<PortalUser> PortalUsers => Set<PortalUser>();

    public DbSet<PortalUserTenant> PortalUserTenants => Set<PortalUserTenant>();
    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<TenantLogo> TenantLogos => Set<TenantLogo>();

    public DbSet<ClientApplication> Applications => Set<ClientApplication>();

    public DbSet<ApplicationCatalogEntry> ApplicationCatalog => Set<ApplicationCatalogEntry>();

    public DbSet<ApplicationTenant> ApplicationTenants => Set<ApplicationTenant>();

    public DbSet<ApplicationApiKey> ApplicationApiKeys => Set<ApplicationApiKey>();

    public DbSet<SubjectTypeAlias> SubjectTypeAliases => Set<SubjectTypeAlias>();

    public DbSet<Source> Sources => Set<Source>();

    public DbSet<SourceChange> SourceChanges => Set<SourceChange>();

    public DbSet<SourceSearchCall> SourceSearchCalls => Set<SourceSearchCall>();

    public DbSet<TenantSource> TenantSources => Set<TenantSource>();

    public DbSet<RiskCategory> RiskCategories => Set<RiskCategory>();

    public DbSet<RiskTerm> RiskTerms => Set<RiskTerm>();

    public DbSet<Subject> Subjects => Set<Subject>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<SupplierImport> SupplierImports => Set<SupplierImport>();

    public DbSet<SupplierImportError> SupplierImportErrors => Set<SupplierImportError>();

    public DbSet<ScreeningRequest> ScreeningRequests => Set<ScreeningRequest>();

    public DbSet<ScreeningSubject> ScreeningSubjects => Set<ScreeningSubject>();

    public DbSet<SourceSearch> SourceSearches => Set<SourceSearch>();

    public DbSet<SourceResult> SourceResults => Set<SourceResult>();

    public DbSet<Finding> Findings => Set<Finding>();

    public DbSet<Evidence> Evidences => Set<Evidence>();

    public DbSet<MonitoringSettings> MonitoringSettings => Set<MonitoringSettings>();

    public DbSet<MonitoringPlan> MonitoringPlans => Set<MonitoringPlan>();

    public DbSet<MonitoringRun> MonitoringRuns => Set<MonitoringRun>();

    public DbSet<MonitoringWindowRecord> MonitoringWindows => Set<MonitoringWindowRecord>();

    public DbSet<SupplierChange> SupplierChanges => Set<SupplierChange>();

    public DbSet<MonitoringRunExclusion> MonitoringRunExclusions => Set<MonitoringRunExclusion>();

    public DbSet<PortalNotification> Notifications => Set<PortalNotification>();

    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();

    public DbSet<EmailDelivery> EmailDeliveries => Set<EmailDelivery>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    /// <summary>The tenant whose rows the global filter shows; <see cref="Guid.Empty"/> (nothing) outside a tenant request.</summary>
    public Guid CurrentTenantId => requestContext.TenantId ?? Guid.Empty;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<ScreeningStatus>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<ScreeningOrigin>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<SearchStatus>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<WebhookStatus>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<EmailStatus>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<SubjectType>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<SupplierStatus>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<MonitoringFrequency>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<MonitoringTrigger>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<MonitoringRunStatus>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<MonitoringWindowStatus>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<SupplierChangeKind>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<MonitoringExclusionReason>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<RiskLevel>().HaveConversion<string>().HaveMaxLength(10);
        configurationBuilder.Properties<ExecutionProfile>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        ConfigureCatalog(modelBuilder);
        ConfigureScreenings(modelBuilder);
        ConfigureSuppliers(modelBuilder);
        ConfigureResults(modelBuilder);
        ConfigureMonitoring(modelBuilder);
        ConfigureDelivery(modelBuilder);

        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(ToSnakeCase(property.Name));
                if (property.ClrType == typeof(Guid) && property.IsPrimaryKey() && entity.FindPrimaryKey()?.Properties.Count == 1)
                {
                    property.ValueGenerated = ValueGenerated.Never;
                }
            }
        }
    }

    /// <summary><c>SubjectKey</c> becomes <c>subject_key</c>.</summary>
    internal static string ToSnakeCase(string name)
    {
        var builder = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                var previousIsLowerOrDigit = i > 0 && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1]));
                var endsAcronym = i > 0 && char.IsUpper(name[i - 1]) && i + 1 < name.Length && char.IsLower(name[i + 1]);
                if (previousIsLowerOrDigit || endsAcronym)
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(c));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static void ConfigureCatalog(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Tenant>(entity =>
        {
            entity.ToTable("tenants");
            entity.Property(e => e.RowVersion).HasColumnName("row_version").IsRowVersion();
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Code).IsUnique();
        });

        modelBuilder.Entity<TenantLogo>(entity =>
        {
            entity.ToTable("tenant_logos");
            entity.HasKey(e => e.TenantCode);
        });

        modelBuilder.Entity<PortalUser>(entity =>
        {
            entity.ToTable("users");
            entity.Property(e => e.RowVersion).HasColumnName("row_version").IsRowVersion();
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Email).IsUnique();
        });

        modelBuilder.Entity<PortalUserTenant>(entity =>
        {
            entity.ToTable("portal_user_tenants");
            entity.HasKey(e => new { e.UserId, e.TenantId });
            entity.HasOne<PortalUser>().WithMany().HasForeignKey(e => e.UserId);
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId);
        });

        modelBuilder.Entity<ClientApplication>(entity =>
        {
            entity.ToTable("applications");
            entity.Property(e => e.RowVersion).HasColumnName("row_version").IsRowVersion();
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Code).IsUnique();
        });

        modelBuilder.Entity<SubjectTypeAlias>(entity =>
        {
            entity.ToTable("subject_type_aliases");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.NormalizedAlias).IsUnique();
            entity.Property(e => e.Alias).HasMaxLength(100);
            entity.Property(e => e.NormalizedAlias).HasMaxLength(100);
        });

        modelBuilder.Entity<ApplicationCatalogEntry>(entity =>
        {
            entity.ToTable("application_catalog");
            entity.HasKey(e => e.Code);
        });

        modelBuilder.Entity<ApplicationApiKey>(entity =>
        {
            entity.ToTable("application_api_keys");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.KeyId).IsUnique();
            entity.HasOne<ClientApplication>().WithMany().HasForeignKey(e => e.ApplicationId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<ApplicationTenant>(entity =>
        {
            entity.ToTable("application_tenants");
            entity.HasKey(e => new { e.ApplicationId, e.TenantId });
            entity.HasOne<ClientApplication>().WithMany().HasForeignKey(e => e.ApplicationId);
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId);
        });

        modelBuilder.Entity<Source>(entity =>
        {
            entity.ToTable("sources");
            entity.Property(e => e.RowVersion).HasColumnName("row_version").IsRowVersion();
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Code).IsUnique();
            entity.Ignore(e => e.IsInternational);
        });

        modelBuilder.Entity<SourceChange>(entity =>
        {
            entity.ToTable("source_changes");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.SourceCode, e.ChangedAt });
        });

        modelBuilder.Entity<TenantSource>(entity =>
        {
            entity.ToTable("tenant_sources");
            entity.HasKey(e => new { e.ApplicationId, e.TenantId, e.SourceId });
            entity.HasOne<ApplicationTenant>().WithMany().HasForeignKey(e => new { e.ApplicationId, e.TenantId });
            entity.HasOne<Source>().WithMany().HasForeignKey(e => e.SourceId);
        });

        modelBuilder.Entity<RiskCategory>(entity =>
        {
            entity.ToTable("risk_categories");
            entity.HasKey(e => e.Id);
            entity.HasMany(e => e.Terms).WithOne().HasForeignKey(t => t.RiskCategoryId);
        });

        modelBuilder.Entity<RiskTerm>(entity =>
        {
            entity.ToTable("risk_terms");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityColumn();
        });
    }

    private void ConfigureScreenings(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Subject>(entity =>
        {
            entity.ToTable("subjects");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.SubjectKey).IsFixedLength().HasMaxLength(64).IsUnicode(false);
            entity.HasIndex(e => new { e.TenantId, e.SubjectKey }).IsUnique();
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<ScreeningRequest>(entity =>
        {
            entity.ToTable("screening_requests");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.RequestHash).IsFixedLength().HasMaxLength(64).IsUnicode(false);
            entity.Property(e => e.SearchScope).HasMaxLength(16);
            entity.Property(e => e.PolicyKey).HasMaxLength(64).IsUnicode(false);
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<ClientApplication>().WithMany().HasForeignKey(e => e.ApplicationId).OnDelete(DeleteBehavior.NoAction);
            entity.HasMany(e => e.Subjects).WithOne().HasForeignKey(s => s.ScreeningRequestId).OnDelete(DeleteBehavior.NoAction);
            entity.HasMany(e => e.Searches).WithOne().HasForeignKey(s => s.ScreeningRequestId).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<ScreeningSubject>(entity =>
        {
            entity.ToTable("screening_subjects");
            entity.HasKey(e => e.Id);
            entity.HasOne(e => e.Subject).WithMany().HasForeignKey(e => e.SubjectId).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<SourceSearchCall>(entity =>
        {
            entity.ToTable("source_search_calls");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.SourceSearchId, e.Attempt }).IsUnique();
            entity.HasIndex(e => new { e.ScreeningRequestId, e.SourceCode, e.Attempt });
            entity.HasIndex(e => e.CreatedAt);
            entity.Property(e => e.FaultKind).HasMaxLength(20);
            entity.Property(e => e.Phase).HasMaxLength(20);
            entity.Property(e => e.ExceptionType).HasMaxLength(SourceCallRedactor.MaxExceptionTypeLength);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<SourceSearch>(entity =>
        {
            entity.ToTable("source_searches");
            entity.HasKey(e => e.Id);
            entity.HasOne<ScreeningSubject>().WithMany().HasForeignKey(e => e.ScreeningSubjectId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<Subject>().WithMany().HasForeignKey(e => e.SubjectId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne(e => e.Source).WithMany().HasForeignKey(e => e.SourceId).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });
    }

    private void ConfigureSuppliers(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Supplier>(entity =>
        {
            entity.ToTable("suppliers");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.SupplierKey).IsFixedLength().HasMaxLength(64).IsUnicode(false);
            entity.Property(e => e.Country).HasMaxLength(2);
            entity.Property(e => e.TradeName).HasMaxLength(300);
            entity.Property(e => e.DocumentType).HasMaxLength(20);
            entity.Property(e => e.ThirdPartyType).HasMaxLength(20);
            entity.Property(e => e.Sector).HasMaxLength(40);
            entity.HasIndex(e => new { e.TenantId, e.SupplierKey }).IsUnique();
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<ScreeningRequest>().WithMany().HasForeignKey(e => e.LastScreeningId).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<SupplierImport>(entity =>
        {
            entity.ToTable("supplier_imports");
            entity.HasKey(e => e.Id);
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.NoAction);
            entity.HasMany(e => e.Errors).WithOne().HasForeignKey(e => e.SupplierImportId).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<SupplierImportError>(entity =>
        {
            entity.ToTable("supplier_import_errors");
            entity.HasKey(e => e.Id);
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });
    }
    private void ConfigureResults(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SourceResult>(entity =>
        {
            entity.ToTable("source_results");
            entity.HasKey(e => e.Id);
            entity.HasOne<Subject>().WithMany().HasForeignKey(e => e.SubjectId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<Source>().WithMany().HasForeignKey(e => e.SourceId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<SourceSearch>().WithMany().HasForeignKey(e => e.SourceSearchId).OnDelete(DeleteBehavior.NoAction);
            entity.HasMany(e => e.Findings).WithOne().HasForeignKey(f => f.SourceResultId);
            entity.HasMany(e => e.Evidences).WithOne().HasForeignKey(f => f.SourceResultId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<Finding>(entity =>
        {
            entity.ToTable("findings");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Relevance).HasPrecision(5, 4);
            entity.Property(e => e.Score).HasPrecision(5, 2);
            entity.Property(e => e.Amount).HasPrecision(19, 4);
            entity.HasOne<Source>().WithMany().HasForeignKey(e => e.SourceId).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<Evidence>(entity =>
        {
            entity.ToTable("evidences");
            entity.HasKey(e => e.Id);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });
    }

    private void ConfigureMonitoring(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MonitoringSettings>(entity =>
        {
            entity.ToTable("monitoring_settings");
            entity.HasKey(e => e.TenantId);
            entity.Property(e => e.TimeOfDay).HasMaxLength(5);
            entity.Property(e => e.TimeZone).HasMaxLength(64);
            entity.Property(e => e.NotifyEmails).HasMaxLength(2000);
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<ClientApplication>().WithMany().HasForeignKey(e => e.ApplicationId).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<MonitoringPlan>(entity =>
        {
            entity.ToTable("monitoring_schedules");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(80);
            entity.Property(e => e.TimeOfDay).HasMaxLength(5);
            entity.Property(e => e.TimeZone).HasMaxLength(64);
            entity.Property(e => e.NotifyEmails).HasMaxLength(2000);
            entity.Property(e => e.ScopeFilter).HasMaxLength(2000);
            entity.HasIndex(e => new { e.TenantId, e.Name }).IsUnique().HasFilter("[deleted_at] IS NULL");
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<ClientApplication>().WithMany().HasForeignKey(e => e.ApplicationId).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId && e.DeletedAt == null);
        });

        modelBuilder.Entity<MonitoringRun>(entity =>
        {
            entity.ToTable("monitoring_runs");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.WindowKey).HasMaxLength(40);
            entity.Property(e => e.ScheduleName).HasMaxLength(80);
            entity.Property(e => e.ScopeLabel).HasMaxLength(300);
            entity.Property(e => e.ScheduleScopeFilter).HasMaxLength(2000);
            entity.HasOne<MonitoringPlan>().WithMany().HasForeignKey(e => e.ScheduleId).OnDelete(DeleteBehavior.NoAction);
            entity.Property(e => e.ErrorCode).HasMaxLength(50);
            entity.Property(e => e.ErrorMessage).HasMaxLength(500);
            entity.HasIndex(e => new { e.TenantId, e.WindowKey }).IsUnique();
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<ClientApplication>().WithMany().HasForeignKey(e => e.ApplicationId).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<MonitoringWindowRecord>(entity =>
        {
            entity.ToTable("monitoring_windows");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.ScheduleId, e.DueAt }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.DueAt });
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<MonitoringPlan>().WithMany().HasForeignKey(e => e.ScheduleId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<MonitoringRun>().WithMany().HasForeignKey(e => e.MonitoringRunId).IsRequired(false).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<SupplierChange>(entity =>
        {
            entity.ToTable("supplier_changes");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.SupplierName).HasMaxLength(300);
            entity.Property(e => e.ErrorCode).HasMaxLength(50);
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<MonitoringRun>().WithMany().HasForeignKey(e => e.MonitoringRunId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<Supplier>().WithMany().HasForeignKey(e => e.SupplierId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<ScreeningRequest>().WithMany().HasForeignKey(e => e.ScreeningId).IsRequired(false).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<MonitoringRunExclusion>(entity =>
        {
            entity.ToTable("monitoring_run_exclusions");
            entity.HasKey(e => e.Id);
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<MonitoringRun>().WithMany().HasForeignKey(e => e.MonitoringRunId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<Supplier>().WithMany().HasForeignKey(e => e.SupplierId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<MonitoringRun>().WithMany().HasForeignKey(e => e.CoveredByRunId).IsRequired(false).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<PortalNotification>(entity =>
        {
            entity.ToTable("notifications");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.NotificationType).HasMaxLength(60);
            entity.Property(e => e.Link).HasMaxLength(300);
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<MonitoringRun>().WithMany().HasForeignKey(e => e.MonitoringRunId).IsRequired(false).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });
    }

    private void ConfigureDelivery(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WebhookDelivery>(entity =>
        {
            entity.ToTable("webhook_deliveries");
            entity.HasKey(e => e.Id);
            entity.HasOne<ClientApplication>().WithMany().HasForeignKey(e => e.ApplicationId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<ScreeningRequest>().WithMany().HasForeignKey(e => e.ScreeningRequestId).IsRequired(false).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<EmailDelivery>(entity =>
        {
            entity.ToTable("email_deliveries");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Recipient).HasMaxLength(320);
            entity.Property(e => e.Subject).HasMaxLength(300);
            entity.Property(e => e.Channel).HasMaxLength(20);
            entity.Property(e => e.AttachmentName).HasMaxLength(260);
            entity.Property(e => e.DedupKey).HasMaxLength(200);
            entity.HasIndex(e => e.DedupKey).IsUnique().HasFilter("[dedup_key] IS NOT NULL");
            entity.Property(e => e.LastError).HasMaxLength(ColumnLengths.LastError);
            entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).IsRequired(false).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<PortalUser>().WithMany().HasForeignKey(e => e.UserId).IsRequired(false).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<MonitoringRun>().WithMany().HasForeignKey(e => e.MonitoringRunId).IsRequired(false).OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("outbox_messages");
            entity.HasKey(e => e.Id);
            entity.HasOne<SourceSearch>().WithMany().HasForeignKey(e => e.SourceSearchId).IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        });
    }
}
