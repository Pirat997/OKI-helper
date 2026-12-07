using Microsoft.AspNetCore.Identity;

namespace Oki.Api.Domain;

public enum AccountType { IKE, IKZE, OKI }
public enum Market { GPW, US, Other }
public enum InstrumentType { Stock, ETF, Bond }
public enum TransactionType { Deposit, Withdrawal, Buy, Sell, Dividend, Fee }

public class AppUser : IdentityUser
{
    public string? DisplayName { get; set; }
}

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

