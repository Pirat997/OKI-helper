using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Oki.Application;
using Oki.Domain;

namespace Oki.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options), IAppDbContext
{
    public DbSet<InvestmentAccount> Accounts => Set<InvestmentAccount>();
    public DbSet<Instrument> Instruments => Set<Instrument>();
    public DbSet<Transaction> Transactions => Set<Transaction>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<InvestmentAccount>(e =>
        {
            e.Property(x => x.Type).HasConversion<string>();
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => new { x.UserId, x.Type }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Transaction>(e =>
        {
            e.Property(x => x.Type).HasConversion<string>();
            e.Property(x => x.Note).HasMaxLength(300);
            e.HasIndex(x => new { x.AccountId, x.Date });
            e.HasOne<InvestmentAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Instrument>().WithMany().HasForeignKey(x => x.InstrumentId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Instrument>(e =>
        {
            e.Property(x => x.Market).HasConversion<string>();
            e.Property(x => x.Type).HasConversion<string>();
            e.Property(x => x.Symbol).HasMaxLength(20);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.HasIndex(x => new { x.Symbol, x.Market }).IsUnique();
        });
    }
}

