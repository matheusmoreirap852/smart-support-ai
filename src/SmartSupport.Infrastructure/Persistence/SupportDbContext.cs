using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSupport.Application.Abstractions;
using SmartSupport.Domain.Jobs;
using SmartSupport.Domain.Tickets;
using SmartSupport.Infrastructure.Jobs;

namespace SmartSupport.Infrastructure.Persistence;

public sealed class SupportDbContext(DbContextOptions<SupportDbContext> options) : DbContext(options)
{
    /// <summary>
    /// Schema próprio da aplicação. No Supabase, o schema "public" é exposto pela Data API (PostgREST);
    /// mantendo as tabelas em "app", elas só são acessíveis pela API .NET.
    /// </summary>
    public const string Schema = "app";

    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Resume> Resumes => Set<Resume>();
    public DbSet<JobOpportunity> JobOpportunities => Set<JobOpportunity>();
    public DbSet<JobApplication> JobApplications => Set<JobApplication>();
    public DbSet<ApplicationEvent> JobApplicationEvents => Set<ApplicationEvent>();
    public DbSet<JobAlert> JobAlerts => Set<JobAlert>();
    public DbSet<JobAlertMatch> JobAlertMatches => Set<JobAlertMatch>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfiguration(new TicketConfiguration());
        modelBuilder.ApplyConfiguration(new ResumeConfiguration());
        modelBuilder.ApplyConfiguration(new JobOpportunityConfiguration());
        modelBuilder.ApplyConfiguration(new JobApplicationConfiguration());
        modelBuilder.ApplyConfiguration(new ApplicationEventConfiguration());
        modelBuilder.ApplyConfiguration(new JobAlertConfiguration());
        modelBuilder.ApplyConfiguration(new JobAlertMatchConfiguration());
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
