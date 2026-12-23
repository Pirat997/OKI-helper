using Microsoft.EntityFrameworkCore;
using Oki.Domain;

namespace Oki.Application;

public interface IAppDbContext
{
    DbSet<InvestmentAccount> Accounts { get; }
    DbSet<Instrument> Instruments { get; }
    DbSet<Transaction> Transactions { get; }
    DbSet<UserProfile> Profiles { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<PriceBar> PriceBars { get; }
    DbSet<FxRate> FxRates { get; }
    DbSet<PortfolioSnapshot> PortfolioSnapshots { get; }
    DbSet<WatchlistItem> WatchlistItems { get; }
    DbSet<TaxYearConfig> TaxYearConfigs { get; }
    DbSet<CalculationRun> CalculationRuns { get; }
    DbSet<TreasuryBondHolding> TreasuryBondHoldings { get; }
    DbSet<GemConfig> GemConfigs { get; }
    DbSet<GemSignal> GemSignals { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface IClock
{
    DateTimeOffset UtcNow { get; }
    DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);
}

public interface ICurrentUser
{
    // Throws when there is no authenticated user; only use behind RequireAuthorization().
    string UserId { get; }
    string? UserIdOrNull { get; }
    bool IsAdmin { get; }
}

public interface IEncryptor
{
    string Encrypt(string plaintext);
    string Decrypt(string ciphertext);
}

public interface IAuditLog
{
    Task LogAsync(string action, string? userId, string? details = null);
}
