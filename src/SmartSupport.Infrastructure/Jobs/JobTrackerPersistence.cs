using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSupport.Application.Jobs;
using SmartSupport.Domain.Jobs;
using SmartSupport.Infrastructure.Persistence;

namespace SmartSupport.Infrastructure.Jobs;

internal sealed class ResumeConfiguration : IEntityTypeConfiguration<Resume>
{
    public void Configure(EntityTypeBuilder<Resume> builder)
    {
        builder.ToTable("resumes");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.OwnerId).HasColumnName("owner_id").HasMaxLength(128).IsRequired();
        builder.Property(r => r.Name).HasMaxLength(Resume.MaxNameLength).IsRequired();
        builder.Property(r => r.Content).IsRequired();
        builder.Property(r => r.FileUrl).HasColumnName("file_url").HasMaxLength(2048);
        builder.Ignore(r => r.DomainEvents);
        builder.HasIndex(r => r.OwnerId);
    }
}

internal sealed class JobOpportunityConfiguration : IEntityTypeConfiguration<JobOpportunity>
{
    public void Configure(EntityTypeBuilder<JobOpportunity> builder)
    {
        builder.ToTable("job_opportunities");
        builder.HasKey(j => j.Id);
        builder.Property(j => j.Id).ValueGeneratedNever();
        builder.Property(j => j.OwnerId).HasColumnName("owner_id").HasMaxLength(128).IsRequired();
        builder.Property(j => j.Title).HasMaxLength(JobOpportunity.MaxTitleLength).IsRequired();
        builder.Property(j => j.Company).HasMaxLength(200).IsRequired();
        builder.Property(j => j.Location).HasMaxLength(200);
        builder.Property(j => j.IsRemote).HasColumnName("is_remote");
        builder.Property(j => j.Salary).HasMaxLength(120);
        builder.Property(j => j.Url).HasMaxLength(2048);
        builder.Property(j => j.Description).IsRequired();
        builder.Property(j => j.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(j => j.ExternalId).HasColumnName("external_id").HasMaxLength(200);
        builder.Property(j => j.PublishedAt).HasColumnName("published_at");
        builder.Property(j => j.CreatedAt).HasColumnName("created_at");
        builder.Ignore(j => j.DomainEvents);
        builder.HasIndex(j => new { j.OwnerId, j.Source, j.ExternalId })
            .IsUnique()
            .HasFilter("external_id IS NOT NULL");
    }
}

internal sealed class JobApplicationConfiguration : IEntityTypeConfiguration<JobApplication>
{
    public void Configure(EntityTypeBuilder<JobApplication> builder)
    {
        builder.ToTable("job_applications");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.OwnerId).HasColumnName("owner_id").HasMaxLength(128).IsRequired();
        builder.Property(a => a.JobOpportunityId).HasColumnName("job_opportunity_id");
        builder.Property(a => a.ResumeId).HasColumnName("resume_id");
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(a => a.AppliedAt).HasColumnName("applied_at");
        builder.Property(a => a.NextStep).HasColumnName("next_step").HasMaxLength(500);
        builder.Property(a => a.NextStepAt).HasColumnName("next_step_at");
        builder.Property(a => a.MatchScore).HasColumnName("match_score");
        builder.Property(a => a.AnalysisJson).HasColumnName("analysis_json");
        builder.Property(a => a.AnalyzedAt).HasColumnName("analyzed_at");
        builder.Property(a => a.CreatedAt).HasColumnName("created_at");
        builder.Property(a => a.UpdatedAt).HasColumnName("updated_at");
        builder.Property(a => a.Version).IsConcurrencyToken();
        builder.Ignore(a => a.DomainEvents);

        builder.HasOne(a => a.Job).WithMany().HasForeignKey(a => a.JobOpportunityId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(a => a.Resume).WithMany().HasForeignKey(a => a.ResumeId).OnDelete(DeleteBehavior.SetNull);
        builder.HasMany(a => a.Events).WithOne().HasForeignKey(e => e.ApplicationId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(a => a.Events).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(a => new { a.OwnerId, a.Status });
        builder.HasIndex(a => new { a.OwnerId, a.JobOpportunityId }).IsUnique();
    }
}

internal sealed class ApplicationEventConfiguration : IEntityTypeConfiguration<ApplicationEvent>
{
    public void Configure(EntityTypeBuilder<ApplicationEvent> builder)
    {
        builder.ToTable("job_application_events");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.ApplicationId).HasColumnName("application_id");
        builder.Property(e => e.Type).HasConversion<string>().HasMaxLength(30);
        builder.Property(e => e.FromStatus).HasColumnName("from_status").HasConversion<string>().HasMaxLength(30);
        builder.Property(e => e.ToStatus).HasColumnName("to_status").HasConversion<string>().HasMaxLength(30);
        builder.Property(e => e.Note).HasMaxLength(4000);
        builder.Property(e => e.OccurredAt).HasColumnName("occurred_at");
        builder.Ignore(e => e.DomainEvents);
        builder.HasIndex(e => new { e.ApplicationId, e.OccurredAt });
    }
}

public sealed class EfJobTrackerRepository(SupportDbContext db) : IJobTrackerRepository
{
    public async Task<IReadOnlyList<Resume>> ListResumesAsync(string ownerId, CancellationToken ct) =>
        await db.Resumes.Where(r => r.OwnerId == ownerId).OrderByDescending(r => r.CreatedAt).ToListAsync(ct);

    public Task<Resume?> GetResumeAsync(string ownerId, Guid id, CancellationToken ct) =>
        db.Resumes.FirstOrDefaultAsync(r => r.OwnerId == ownerId && r.Id == id, ct);

    public async Task AddResumeAsync(Resume resume, CancellationToken ct) => await db.Resumes.AddAsync(resume, ct);

    public void RemoveResume(Resume resume) => db.Resumes.Remove(resume);

    public Task<bool> ResumeInUseAsync(string ownerId, Guid id, CancellationToken ct) =>
        db.JobApplications.AnyAsync(a => a.OwnerId == ownerId && a.ResumeId == id, ct);

    public Task<JobOpportunity?> GetJobAsync(string ownerId, Guid id, CancellationToken ct) =>
        db.JobOpportunities.FirstOrDefaultAsync(j => j.OwnerId == ownerId && j.Id == id, ct);

    public Task<JobOpportunity?> FindJobAsync(string ownerId, JobSource source, string externalId, CancellationToken ct) =>
        db.JobOpportunities.FirstOrDefaultAsync(j => j.OwnerId == ownerId && j.Source == source && j.ExternalId == externalId, ct);

    public async Task<IReadOnlyCollection<string>> SavedExternalIdsAsync(string ownerId, JobSource source,
        IReadOnlyCollection<string> externalIds, CancellationToken ct) =>
        await db.JobOpportunities
            .Where(j => j.OwnerId == ownerId && j.Source == source && j.ExternalId != null && externalIds.Contains(j.ExternalId))
            .Select(j => j.ExternalId!)
            .ToListAsync(ct);

    public async Task AddJobAsync(JobOpportunity job, CancellationToken ct) => await db.JobOpportunities.AddAsync(job, ct);

    public async Task<IReadOnlyList<JobApplication>> ListApplicationsAsync(string ownerId, ApplicationStatus? status, CancellationToken ct)
    {
        var query = WithDetails().AsNoTracking().Where(a => a.OwnerId == ownerId);
        if (status is not null) query = query.Where(a => a.Status == status);
        return await query.OrderByDescending(a => a.UpdatedAt).ToListAsync(ct);
    }

    public Task<JobApplication?> GetApplicationAsync(string ownerId, Guid id, CancellationToken ct) =>
        WithDetails().FirstOrDefaultAsync(a => a.OwnerId == ownerId && a.Id == id, ct);

    public Task<JobApplication?> FindApplicationByJobAsync(string ownerId, Guid jobId, CancellationToken ct) =>
        db.JobApplications.FirstOrDefaultAsync(a => a.OwnerId == ownerId && a.JobOpportunityId == jobId, ct);

    public async Task AddApplicationAsync(JobApplication application, CancellationToken ct) =>
        await db.JobApplications.AddAsync(application, ct);

    public void RemoveApplication(JobApplication application) => db.JobApplications.Remove(application);

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);

    private IQueryable<JobApplication> WithDetails() =>
        db.JobApplications
            .Include(a => a.Job)
            .Include(a => a.Resume)
            .Include(a => a.Events)
            .AsSplitQuery();
}
