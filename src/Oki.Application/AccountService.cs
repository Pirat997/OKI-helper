using Microsoft.EntityFrameworkCore;
using Oki.Domain;

namespace Oki.Application;

public record AccountRequest(AccountType Type, string Name, string? Provider, DateOnly? OpenedOn, string? Currency);
public record AccountDto(int Id, AccountType Type, string Name, string? Provider, DateOnly? OpenedOn, string Currency);

public class AccountService(IAppDbContext db, ICurrentUser user)
{
    private static AccountDto ToDto(InvestmentAccount a) => new(a.Id, a.Type, a.Name, a.Provider, a.OpenedOn, a.Currency);

    private static Dictionary<string, string[]>? Validate(AccountRequest r)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(r.Name)) errors["name"] = ["Name is required"];
        if (!string.IsNullOrWhiteSpace(r.Currency) && r.Currency.Trim().Length != 3) errors["currency"] = ["Currency must be a 3-letter code"];
        return errors.Count > 0 ? errors : null;
    }

    public async Task<IReadOnlyList<AccountDto>> ListAsync()
    {
        var list = await db.Accounts.Where(a => a.UserId == user.UserId).OrderBy(a => a.Type).ToListAsync();
        return list.Select(ToDto).ToList();
    }

    public async Task<Result<AccountDto>> GetAsync(int id)
    {
        var a = await db.Accounts.FirstOrDefaultAsync(x => x.Id == id && x.UserId == user.UserId);
        return a is null ? Result<AccountDto>.NotFound() : Result<AccountDto>.Ok(ToDto(a));
    }

    public async Task<Result<AccountDto>> CreateAsync(AccountRequest r)
    {
        var uid = user.UserId;
        if (Validate(r) is { } err) return Result<AccountDto>.Invalid(err);
        if (AccountTypes.IsCappedToOne(r.Type) && await db.Accounts.AnyAsync(a => a.UserId == uid && a.Type == r.Type))
            return Result<AccountDto>.Conflict($"You already have an {r.Type} account.");
        var a = new InvestmentAccount
        {
            UserId = uid, Type = r.Type, Name = r.Name.Trim(), Provider = r.Provider, OpenedOn = r.OpenedOn,
            Currency = string.IsNullOrWhiteSpace(r.Currency) ? "PLN" : r.Currency.Trim().ToUpperInvariant(),
        };
        db.Accounts.Add(a);
        await db.SaveChangesAsync();
        return Result<AccountDto>.Ok(ToDto(a));
    }

    public async Task<Result<AccountDto>> UpdateAsync(int id, AccountRequest r)
    {
        var uid = user.UserId;
        var a = await db.Accounts.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid);
        if (a is null) return Result<AccountDto>.NotFound();
        if (Validate(r) is { } err) return Result<AccountDto>.Invalid(err);
        if (r.Type != a.Type && AccountTypes.IsCappedToOne(r.Type) && await db.Accounts.AnyAsync(x => x.UserId == uid && x.Type == r.Type))
            return Result<AccountDto>.Conflict($"You already have an {r.Type} account.");
        a.Type = r.Type; a.Name = r.Name.Trim(); a.Provider = r.Provider; a.OpenedOn = r.OpenedOn;
        a.Currency = string.IsNullOrWhiteSpace(r.Currency) ? "PLN" : r.Currency.Trim().ToUpperInvariant();
        await db.SaveChangesAsync();
        return Result<AccountDto>.Ok(ToDto(a));
    }

    public async Task<Result<None>> DeleteAsync(int id)
    {
        var a = await db.Accounts.FirstOrDefaultAsync(x => x.Id == id && x.UserId == user.UserId);
        if (a is null) return Result<None>.NotFound();
        db.Accounts.Remove(a);
        await db.SaveChangesAsync();
        return Result<None>.Ok(default);
    }
}
