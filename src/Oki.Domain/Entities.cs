namespace Oki.Domain;

// IKE/IKZE/OKI are retirement wrappers capped at one account per user (legal rule).
// Brokerage/Cash are taxable/plain accounts and allow many per user.
public enum AccountType { IKE, IKZE, OKI, Brokerage, Cash }
public enum Market { GPW, US, Other }
public enum InstrumentType { Stock, ETF, Bond }
// Split adjusts a held instrument's Quantity by a ratio (e.g. 2 for a 2-for-1 split) with no cash effect.
public enum TransactionType { Deposit, Withdrawal, Buy, Sell, Dividend, Fee, Interest, Tax, TransferIn, TransferOut, Split }

public class InvestmentAccount
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public AccountType Type { get; set; }
    public string Name { get; set; } = "";
    public string? Provider { get; set; }
    public DateOnly? OpenedOn { get; set; }
    public string Currency { get; set; } = "PLN";
}

public class Instrument
{
    public int Id { get; set; }
    public string Symbol { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Isin { get; set; }
    public Market Market { get; set; }
    public InstrumentType Type { get; set; }
    public string Currency { get; set; } = "PLN";
    // Null for instruments created before ownership tracking existed (admin-only to edit).
    public string? CreatedByUserId { get; set; }
    // Symbol used to fetch quotes (e.g. Yahoo). Null means derive it from Market+Symbol (see InstrumentService.DefaultProviderSymbol).
    public string? ProviderSymbol { get; set; }
}

public class Transaction
{
    public int Id { get; set; }
    public int AccountId { get; set; }
    public TransactionType Type { get; set; }
    public DateOnly Date { get; set; }
    public int? InstrumentId { get; set; }
    // For Split, Quantity holds the split ratio (new shares per old share) instead of a traded quantity.
    public decimal? Quantity { get; set; }
    public decimal? Price { get; set; }
    public decimal Commission { get; set; }
    // Cash amount for Deposit/Withdrawal/Dividend/Fee/Interest/Tax/Transfer*; for Buy/Sell it is derived from quantity, price and commission.
    public decimal Amount { get; set; }
    public string? Note { get; set; }
    // Currency the Amount/Price is denominated in; FxRate (to PLN) is recorded for future FX reporting (Phase 3) and is
    // not yet applied to cash/P&L math, which still treats all amounts at face value (see AGENTS.md known limitations).
    public string Currency { get; set; } = "PLN";
    public decimal FxRate { get; set; } = 1m;
}


public enum TaxScale { Progressive, Linear }

// Marks a property whose value is encrypted at rest (AES-256-GCM value converter in Infrastructure).
// Encrypted columns can't be filtered or aggregated in SQL.
[AttributeUsage(AttributeTargets.Property)]
public sealed class EncryptedAttribute : Attribute;

public class UserProfile
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public string BaseCurrency { get; set; } = "PLN";
    public string Locale { get; set; } = "pl";
    public TaxScale TaxScale { get; set; } = TaxScale.Progressive;
    [Encrypted] public decimal? GrossSalary { get; set; }
}

public class AuditLog
{
    public int Id { get; set; }
    public DateTimeOffset At { get; set; }
    public string? UserId { get; set; }
    public string Action { get; set; } = "";
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    // Never contains sensitive values: only property names for updates or short event notes.
    public string? Details { get; set; }
}

public static class Roles
{
    public const string User = "User";
    public const string Admin = "Admin";
}

public static class AccountTypes
{
    // IKE/IKZE/OKI are retirement wrappers capped at one per user by law; Brokerage/Cash allow many.
    public static readonly AccountType[] OnePerUser = [AccountType.IKE, AccountType.IKZE, AccountType.OKI];
    public static bool IsCappedToOne(AccountType t) => OnePerUser.Contains(t);
}

public class PriceBar
{
    public int Id { get; set; }
    public int InstrumentId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Close { get; set; }
    public decimal? AdjClose { get; set; }
    public string Currency { get; set; } = "PLN";
    public string Source { get; set; } = "Yahoo";
}

public class FxRate
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public string Currency { get; set; } = "PLN";
    public decimal Mid { get; set; }
}

public class PortfolioSnapshot
{
    public int Id { get; set; }
    public int AccountId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Value { get; set; }
    public decimal Cost { get; set; }
    public decimal Cash { get; set; }
    public string Currency { get; set; } = "PLN";
}

public class WatchlistItem
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public int InstrumentId { get; set; }
    public DateTime CreatedAt { get; set; }
}
