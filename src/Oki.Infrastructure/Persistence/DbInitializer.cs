using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Oki.Infrastructure.Persistence;

public static class DbInitializer
{
    // Databases created before migrations existed (via EnsureCreated) already have the InitialCreate schema:
    // mark that migration as applied instead of trying to create the tables again.
    public static async Task MigrateWithBaselineAsync(this AppDbContext db)
    {
        var migrations = db.GetService<IMigrationsAssembly>().Migrations.Keys.Order().ToList();
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        if (applied.Count == 0 && migrations.Count > 0 && await db.Database.CanConnectAsync() && await HasLegacyTablesAsync(db))
        {
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TABLE IF NOT EXISTS \"__EFMigrationsHistory\" (\"MigrationId\" TEXT NOT NULL CONSTRAINT \"PK___EFMigrationsHistory\" PRIMARY KEY, \"ProductVersion\" TEXT NOT NULL)");
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ({0}, {1})",
                migrations[0], typeof(DbContext).Assembly.GetName().Version!.ToString(3));
        }
        await db.Database.MigrateAsync();
    }

    private static async Task<bool> HasLegacyTablesAsync(AppDbContext db)
    {
        var conn = db.Database.GetDbConnection();
        var wasClosed = conn.State == System.Data.ConnectionState.Closed;
        if (wasClosed) await conn.OpenAsync();
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='Accounts'";
            return Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0;
        }
        finally { if (wasClosed) await conn.CloseAsync(); }
    }
}
