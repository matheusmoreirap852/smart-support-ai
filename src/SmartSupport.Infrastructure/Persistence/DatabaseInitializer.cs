using Microsoft.EntityFrameworkCore;

namespace SmartSupport.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(SupportDbContext db, CancellationToken ct = default)
    {
        if (db.Database.IsRelational())
            await db.Database.MigrateAsync(ct);
        else
            await db.Database.EnsureCreatedAsync(ct);
    }
}
