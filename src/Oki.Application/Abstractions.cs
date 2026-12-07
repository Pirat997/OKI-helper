using Microsoft.EntityFrameworkCore;
using Oki.Domain;

namespace Oki.Application;

public interface IAppDbContext
{
    DbSet<InvestmentAccount> Accounts { get; }
    DbSet<Instrument> Instruments { get; }
    DbSet<Transaction> Transactions { get; }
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
}
