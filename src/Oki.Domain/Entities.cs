namespace Oki.Domain;

public enum AccountType { IKE, IKZE, OKI }
public enum Market { GPW, US, Other }
public enum InstrumentType { Stock, ETF, Bond }
public enum TransactionType { Deposit, Withdrawal, Buy, Sell, Dividend, Fee }

public class InvestmentAccount
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public AccountType Type { get; set; }
    public string Name { get; set; } = "";
    public string? Provider { get; set; }
    public DateOnly? OpenedOn { get; set; }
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
}

public class Transaction
{
    public int Id { get; set; }
    public int AccountId { get; set; }
    public TransactionType Type { get; set; }
    public DateOnly Date { get; set; }
    public int? InstrumentId { get; set; }
    public decimal? Quantity { get; set; }
    public decimal? Price { get; set; }
    public decimal Commission { get; set; }
    // Cash amount for Deposit/Withdrawal/Dividend/Fee; for Buy/Sell it is derived from quantity, price and commission.
    public decimal Amount { get; set; }
    public string? Note { get; set; }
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
