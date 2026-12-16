using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSupport.Application.Jobs;
using SmartSupport.Domain.Jobs;
using SmartSupport.Infrastructure.Persistence;

namespace SmartSupport.Infrastructure.Jobs;

internal sealed class JobAlertConfiguration : IEntityTypeConfiguration<JobAlert>
{
    public void Configure(EntityTypeBuilder<JobAlert> builder)
    {
        builder.ToTable("job_alerts");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.OwnerId).HasColumnName("owner_id").HasMaxLength(200).IsRequired();
        builder.Property(a => a.Name).HasMaxLength(JobAlert.MaxNameLength).IsRequired();
        builder.Property(a => a.Keywords).HasMaxLength(JobAlert.MaxKeywordsLength).IsRequired();
        builder.Property(a => a.Location).HasMaxLength(200);
        builder.Property(a => a.Workplace).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Seniority).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Contract).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.MinSalary).HasColumnName("min_salary").HasPrecision(12, 2);
        builder.Property(a => a.Sources).HasMaxLength(200);
        builder.Property(a => a.CreatedAt).HasColumnName("created_at");
        builder.Property(a => a.LastRunAt).HasColumnName("last_run_at");
        builder.Property(a => a.LastRunNew).HasColumnName("last_run_new");
        builder.Property(a => a.LastRunError).HasColumnName("last_run_error").HasMaxLength(500);
        builder.Ignore(a => a.SourceList);
        builder.Ignore(a => a.DomainEvents);
        builder.HasIndex(a => a.OwnerId);
        builder.HasIndex(a => new { a.Enabled, a.LastRunAt });
    }
}

internal sealed class JobAlertMatchConfiguration : IEntityTypeConfiguration<JobAlertMatch>
{
    public void Configure(EntityTypeBuilder<JobAlertMatch> builder)
    {
        builder.ToTable("job_alert_matches");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.OwnerId).HasColumnName("owner_id").HasMaxLength(200).IsRequired();
        builder.Property(m => m.AlertId).HasColumnName("alert_id");
        builder.Property(m => m.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.ExternalId).HasColumnName("external_id").HasMaxLength(200).IsRequired();
        builder.Property(m => m.DedupeKey).HasColumnName("dedupe_key").HasMaxLength(450).IsRequired();
        builder.Property(m => m.Title).HasMaxLength(JobOpportunity.MaxTitleLength).IsRequired();
        builder.Property(m => m.Company).HasMaxLength(200).IsRequired();
        builder.Property(m => m.Location).HasMaxLength(200);
        builder.Property(m => m.IsRemote).HasColumnName("is_remote");
        builder.Property(m => m.Workplace).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Seniority).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Contract).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Salary).HasMaxLength(120);
        builder.Property(m => m.Url).HasMaxLength(2048).IsRequired();
        builder.Property(m => m.Description).HasMaxLength(JobAlertMatch.MaxDescriptionLength).IsRequired();
        builder.Property(m => m.PublishedAt).HasColumnName("published_at");
        builder.Property(m => m.FoundAt).HasColumnName("found_at");
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
        builder.Ignore(m => m.DomainEvents);

        builder.HasOne<JobAlert>().WithMany().HasForeignKey(m => m.AlertId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(m => new { m.OwnerId, m.DedupeKey }).IsUnique();
        builder.HasIndex(m => new { m.OwnerId, m.Status, m.FoundAt });
    }
}

public sealed class EfJobAlertRepository(SupportDbContext db) : IJobAlertRepository
{
    public async Task<IReadOnlyList<JobAlert>> ListAlertsAsync(string ownerId, CancellationToken ct) =>
        await db.JobAlerts.Where(a => a.OwnerId == ownerId).OrderBy(a => a.CreatedAt).ToListAsync(ct);

    public Task<JobAlert?> GetAlertAsync(string ownerId, Guid id, CancellationToken ct) =>
        db.JobAlerts.FirstOrDefaultAsync(a => a.OwnerId == ownerId && a.Id == id, ct);

    public async Task<IReadOnlyList<JobAlert>> ListDueAlertsAsync(DateTimeOffset since, CancellationToken ct) =>
        await db.JobAlerts
            .Where(a => a.Enabled && (a.LastRunAt == null || a.LastRunAt < since))
            .OrderBy(a => a.LastRunAt)
            .Take(200)
            .ToListAsync(ct);

    public async Task AddAlertAsync(JobAlert alert, CancellationToken ct) => await db.JobAlerts.AddAsync(alert, ct);

    public async Task RemoveAlertAsync(JobAlert alert, CancellationToken ct)
    {
        // Remove as vagas da rotina também no banco em memória (sem cascade real).
        var matches = await db.JobAlertMatches.Where(m => m.AlertId == alert.Id).ToListAsync(ct);
        db.JobAlertMatches.RemoveRange(matches);
        db.JobAlerts.Remove(alert);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountNewByAlertAsync(string ownerId, CancellationToken ct) =>
        await db.JobAlertMatches
            .Where(m => m.OwnerId == ownerId && m.Status == AlertMatchStatus.New)
            .GroupBy(m => m.AlertId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

    public async Task<IReadOnlyList<JobAlertMatch>> ListMatchesAsync(string ownerId, AlertMatchStatus? status, Guid? alertId,
        int limit, CancellationToken ct)
    {
        var query = db.JobAlertMatches.AsNoTracking().Where(m => m.OwnerId == ownerId);
        query = status is null
            ? query.Where(m => m.Status != AlertMatchStatus.Dismissed)
            : query.Where(m => m.Status == status);
        if (alertId is not null) query = query.Where(m => m.AlertId == alertId);
        return await query.OrderByDescending(m => m.FoundAt).ThenByDescending(m => m.PublishedAt).Take(limit).ToListAsync(ct);
    }

    public Task<JobAlertMatch?> GetMatchAsync(string ownerId, Guid id, CancellationToken ct) =>
        db.JobAlertMatches.FirstOrDefaultAsync(m => m.OwnerId == ownerId && m.Id == id, ct);

    public async Task<IReadOnlyCollection<string>> ExistingKeysAsync(string ownerId, IReadOnlyCollection<string> keys, CancellationToken ct) =>
        keys.Count == 0
            ? []
            : await db.JobAlertMatches
                .Where(m => m.OwnerId == ownerId && keys.Contains(m.DedupeKey))
                .Select(m => m.DedupeKey)
                .ToListAsync(ct);

    public async Task AddMatchesAsync(IEnumerable<JobAlertMatch> matches, CancellationToken ct) =>
        await db.JobAlertMatches.AddRangeAsync(matches, ct);

    public async Task<int> MarkAllSeenAsync(string ownerId, CancellationToken ct)
    {
        var fresh = await db.JobAlertMatches.Where(m => m.OwnerId == ownerId && m.Status == AlertMatchStatus.New).ToListAsync(ct);
        foreach (var match in fresh) match.SetStatus(AlertMatchStatus.Seen);
        await db.SaveChangesAsync(ct);
        return fresh.Count;
    }

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
