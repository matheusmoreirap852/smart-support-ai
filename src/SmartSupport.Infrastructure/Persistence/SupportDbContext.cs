using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSupport.Application.Abstractions;
using SmartSupport.Domain.Tickets;
using SmartSupport.Domain.Jobs;

namespace SmartSupport.Infrastructure.Persistence;

public sealed class SupportDbContext(DbContextOptions<SupportDbContext> options) : DbContext(options)
{
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<JobOpportunity> JobOpportunities => Set<JobOpportunity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new TicketConfiguration());
        modelBuilder.ApplyConfiguration(new JobOpportunityConfiguration());
    }
}

/// <summary>Mapeamento do agregado sem poluir o domínio com atributos de ORM.</summary>
internal sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> builder)
    {
        builder.ToTable("tickets");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Title).HasMaxLength(Ticket.MaxTitleLength).IsRequired();
        builder.Property(t => t.Description).IsRequired();
        builder.Property(t => t.CustomerEmail)
            .HasConversion(e => e.Value, v => CustomerEmail.Create(v))
            .HasColumnName("customer_email")
            .HasMaxLength(254);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Priority).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Category).HasConversion<string>().HasMaxLength(30);
        builder.Property(t => t.Version).IsConcurrencyToken(); // concorrência otimista
        builder.Ignore(t => t.DomainEvents);
        builder.Ignore(t => t.RequiresHumanReview);
        builder.HasIndex(t => new { t.Status, t.CreatedAt });
    }
}

internal sealed class JobOpportunityConfiguration : IEntityTypeConfiguration<JobOpportunity>
{
    public void Configure(EntityTypeBuilder<JobOpportunity> builder)
    {
        builder.ToTable("job_opportunities");
        builder.HasKey(opportunity => opportunity.Id);
        builder.Property(opportunity => opportunity.OwnerId).HasMaxLength(200).IsRequired();
        builder.Property(opportunity => opportunity.Company).HasMaxLength(JobOpportunity.MaxTextLength).IsRequired();
        builder.Property(opportunity => opportunity.Role).HasMaxLength(JobOpportunity.MaxTextLength).IsRequired();
        builder.Property(opportunity => opportunity.Description).IsRequired();
        builder.Property(opportunity => opportunity.SourceUrl).HasMaxLength(2048);
        builder.Property(opportunity => opportunity.Location).HasMaxLength(JobOpportunity.MaxTextLength);
        builder.Property(opportunity => opportunity.Workplace).HasConversion<string>().HasMaxLength(20);
        builder.Property(opportunity => opportunity.VacancyStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(opportunity => opportunity.ApplicationStage).HasConversion<string>().HasMaxLength(20);
        builder.Property(opportunity => opportunity.ResumeVersion).HasMaxLength(JobOpportunity.MaxTextLength);
        builder.Property(opportunity => opportunity.Notes).HasMaxLength(4000);
        builder.HasIndex(opportunity => new { opportunity.OwnerId, opportunity.CreatedAt });
        builder.HasIndex(opportunity => new { opportunity.OwnerId, opportunity.VacancyStatus, opportunity.ApplicationStage });
    }
}

public sealed class EfTicketRepository(SupportDbContext db) : ITicketRepository
{
    public async Task AddAsync(Ticket ticket, CancellationToken ct) => await db.Tickets.AddAsync(ticket, ct);

    public Task<Ticket?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<IReadOnlyList<Ticket>> ListAsync(TicketStatus? status, int page, int pageSize, CancellationToken ct)
    {
        var query = db.Tickets.AsNoTracking();
        if (status is not null)
            query = query.Where(t => t.Status == status);

        return await query
            .OrderByDescending(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);
    }

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

public sealed class EfJobOpportunityRepository(SupportDbContext db) : IJobOpportunityRepository
{
    public async Task AddAsync(JobOpportunity opportunity, CancellationToken ct) =>
        await db.JobOpportunities.AddAsync(opportunity, ct);

    public Task<JobOpportunity?> GetByIdAsync(Guid id, string ownerId, CancellationToken ct) =>
        db.JobOpportunities.FirstOrDefaultAsync(opportunity =>
            opportunity.Id == id && opportunity.OwnerId == ownerId, ct);

    public async Task<IReadOnlyList<JobOpportunity>> ListAsync(
        string ownerId,
        VacancyStatus? vacancyStatus,
        ApplicationStage? stage,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = db.JobOpportunities.AsNoTracking().Where(opportunity => opportunity.OwnerId == ownerId);
        if (vacancyStatus is not null)
            query = query.Where(opportunity => opportunity.VacancyStatus == vacancyStatus);
        if (stage is not null)
            query = query.Where(opportunity => opportunity.ApplicationStage == stage);

        return await query
            .OrderByDescending(opportunity => opportunity.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);
    }

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
