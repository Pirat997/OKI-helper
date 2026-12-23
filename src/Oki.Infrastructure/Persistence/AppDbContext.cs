using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Oki.Application;
using Oki.Domain;

namespace Oki.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options, IEncryptor encryptor) : IdentityDbContext<AppUser>(options), IAppDbContext
{
    public DbSet<InvestmentAccount> Accounts => Set<InvestmentAccount>();
    public DbSet<Instrument> Instruments => Set<Instrument>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<UserProfile> Profiles => Set<UserProfile>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<PriceBar> PriceBars => Set<PriceBar>();
    public DbSet<FxRate> FxRates => Set<FxRate>();
    public DbSet<PortfolioSnapshot> PortfolioSnapshots => Set<PortfolioSnapshot>();
    public DbSet<WatchlistItem> WatchlistItems => Set<WatchlistItem>();
    public DbSet<TaxYearConfig> TaxYearConfigs => Set<TaxYearConfig>();
    public DbSet<CalculationRun> CalculationRuns => Set<CalculationRun>();
    public DbSet<TreasuryBondHolding> TreasuryBondHoldings => Set<TreasuryBondHolding>();
    public DbSet<GemConfig> GemConfigs => Set<GemConfig>();
    public DbSet<GemSignal> GemSignals => Set<GemSignal>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<InvestmentAccount>(e =>
        {
            e.Property(x => x.Type).HasConversion<string>();
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Currency).HasMaxLength(3);
            // Only IKE/IKZE/OKI are capped at one per user; Brokerage/Cash allow many, so the unique index is filtered.
            e.HasIndex(x => new { x.UserId, x.Type }).IsUnique()
                .HasFilter($"\"{nameof(InvestmentAccount.Type)}\" IN ('{AccountType.IKE}', '{AccountType.IKZE}', '{AccountType.OKI}')");
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Transaction>(e =>
        {
            e.Property(x => x.Type).HasConversion<string>();
            e.Property(x => x.Note).HasMaxLength(300);
            e.Property(x => x.Currency).HasMaxLength(3);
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
            e.Property(x => x.ProviderSymbol).HasMaxLength(20);
            e.HasIndex(x => new { x.Symbol, x.Market }).IsUnique();
        });
        b.Entity<UserProfile>(e =>
        {
            e.Property(x => x.TaxScale).HasConversion<string>();
            e.Property(x => x.BaseCurrency).HasMaxLength(3);
            e.Property(x => x.Locale).HasMaxLength(10);
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<AuditLog>(e =>
        {
            e.Property(x => x.Action).HasMaxLength(50);
            e.Property(x => x.EntityType).HasMaxLength(50);
            e.Property(x => x.EntityId).HasMaxLength(50);
            e.Property(x => x.Details).HasMaxLength(500);
            e.HasIndex(x => x.UserId);
        });
        b.Entity<PriceBar>(e =>
        {
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Source).HasMaxLength(20);
            e.HasIndex(x => new { x.InstrumentId, x.Date }).IsUnique();
            e.HasOne<Instrument>().WithMany().HasForeignKey(x => x.InstrumentId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<FxRate>(e =>
        {
            e.Property(x => x.Currency).HasMaxLength(3);
            e.HasIndex(x => new { x.Currency, x.Date }).IsUnique();
        });
        b.Entity<PortfolioSnapshot>(e =>
        {
            e.Property(x => x.Currency).HasMaxLength(3);
            e.HasIndex(x => new { x.AccountId, x.Date }).IsUnique();
            e.HasOne<InvestmentAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<WatchlistItem>(e =>
        {
            e.Property(x => x.UserId).HasMaxLength(450);
            e.HasIndex(x => new { x.UserId, x.InstrumentId }).IsUnique();
            e.HasOne<Instrument>().WithMany().HasForeignKey(x => x.InstrumentId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<TaxYearConfig>(e =>
        {
            e.HasKey(x => x.Year);
            e.Property(x => x.Year).ValueGeneratedNever();
            e.HasData(TaxYearConfig.SeedData());
        });
        b.Entity<CalculationRun>(e =>
        {
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<TreasuryBondHolding>(e =>
        {
            e.Property(x => x.Series).HasConversion<string>();
            e.HasOne<InvestmentAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<GemConfig>(e =>
        {
            // One GEM configuration per user.
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<GemSignal>(e =>
        {
            e.Property(x => x.Signal).HasConversion<string>();
            e.Property(x => x.EngineVersion).HasMaxLength(20);
            e.HasIndex(x => new { x.UserId, x.Date }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        ApplyEncryption(b);
    }

    // The model (and so these converters) is cached per process: the encryptor must be a singleton with a fixed key.
    private void ApplyEncryption(ModelBuilder b)
    {
        foreach (var prop in b.Model.GetEntityTypes().SelectMany(t => t.GetProperties())
                     .Where(p => p.PropertyInfo?.GetCustomAttribute<EncryptedAttribute>() is not null).ToList())
        {
            var type = Nullable.GetUnderlyingType(prop.ClrType) ?? prop.ClrType;
            if (type == typeof(string))
                prop.SetValueConverter(new ValueConverter<string, string>(v => encryptor.Encrypt(v), v => encryptor.Decrypt(v)));
            else if (type == typeof(decimal))
                prop.SetValueConverter(new ValueConverter<decimal, string>(
                    v => encryptor.Encrypt(v.ToString(CultureInfo.InvariantCulture)),
                    v => decimal.Parse(encryptor.Decrypt(v), CultureInfo.InvariantCulture)));
            else throw new NotSupportedException($"[Encrypted] is not supported on {prop.ClrType.Name}.");
        }
    }
}
