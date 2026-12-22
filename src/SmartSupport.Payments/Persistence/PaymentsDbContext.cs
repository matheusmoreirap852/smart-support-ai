using Microsoft.EntityFrameworkCore;
using SmartSupport.Payments.Domain;

namespace SmartSupport.Payments.Persistence;

public sealed class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : DbContext(options)
{
    /// <summary>Schema próprio: no Supabase, o schema "public" fica exposto pela Data API.</summary>
    public const string Schema = "payments";

    public DbSet<PaymentOrder> Orders => Set<PaymentOrder>();
    public DbSet<PaymentTransaction> Transactions => Set<PaymentTransaction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<PaymentOrder>(builder =>
        {
            builder.ToTable("payment_orders");
            builder.HasKey(order => order.Id);
            builder.Property(order => order.Id).ValueGeneratedNever();
            builder.Property(order => order.IdempotencyKey).HasMaxLength(100).IsRequired();
            builder.HasIndex(order => order.IdempotencyKey).IsUnique();
            builder.Property(order => order.RequestFingerprint).HasMaxLength(64).IsRequired();
            builder.Property(order => order.OfferId).HasMaxLength(100).IsRequired();
            builder.Property(order => order.OfferName).HasMaxLength(200).IsRequired();
            builder.Property(order => order.CustomerEmail).HasMaxLength(254).IsRequired();
            builder.Property(order => order.Amount).HasPrecision(12, 2);
            builder.Property(order => order.Currency).HasMaxLength(3).IsRequired();
            builder.Property(order => order.ProviderOrderId).HasMaxLength(100);
            builder.Property(order => order.CheckoutUrl).HasMaxLength(2048);
            builder.Property(order => order.Status).HasConversion<string>().HasMaxLength(20);
            builder.Property(order => order.Fulfillment).HasConversion<string>().HasMaxLength(20);
            builder.HasIndex(order => new { order.Status, order.CreatedAt });
            builder.HasMany(order => order.Transactions)
                .WithOne(transaction => transaction.Order)
                .HasForeignKey(transaction => transaction.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PaymentTransaction>(builder =>
        {
            builder.ToTable("payment_transactions");
            builder.HasKey(transaction => transaction.Id);
            // O id é gerado no domínio; sem isso o EF trata a transação nova como existente e o UPDATE falha.
            builder.Property(transaction => transaction.Id).ValueGeneratedNever();
            builder.Property(transaction => transaction.ProviderPaymentId).HasMaxLength(100).IsRequired();
            builder.HasIndex(transaction => transaction.ProviderPaymentId).IsUnique();
            builder.Property(transaction => transaction.Status).HasMaxLength(40);
            builder.Property(transaction => transaction.StatusDetail).HasMaxLength(200);
            builder.Property(transaction => transaction.Amount).HasPrecision(12, 2);
            builder.Property(transaction => transaction.Currency).HasMaxLength(3);
        });
    }
}
