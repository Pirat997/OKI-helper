using Microsoft.EntityFrameworkCore;
using Oki.Domain;

namespace Oki.Application;

public record AccountRequest(AccountType Type, string Name, string? Provider, DateOnly? OpenedOn);
public record AccountDto(int Id, AccountType Type, string Name, string? Provider, DateOnly? OpenedOn);

public class AccountService(IAppDbContext db, ICurrentUser user)
{
    private static AccountDto ToDto(InvestmentAccount a) => new(a.Id, a.Type, a.Name, a.Provider, a.OpenedOn);

    private static Dictionary<string, string[]> NameRequired => new() { ["name"] = ["Name is required"] };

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
        if (string.IsNullOrWhiteSpace(r.Name)) return Result<AccountDto>.Invalid(NameRequired);
        if (await db.Accounts.AnyAsync(a => a.UserId == uid && a.Type == r.Type))
            return Result<AccountDto>.Conflict($"You already have an {r.Type} account.");
        var a = new InvestmentAccount { UserId = uid, Type = r.Type, Name = r.Name.Trim(), Provider = r.Provider, OpenedOn = r.OpenedOn };
        db.Accounts.Add(a);
        await db.SaveChangesAsync();
        return Result<AccountDto>.Ok(ToDto(a));
    }

    public async Task<Result<AccountDto>> UpdateAsync(int id, AccountRequest r)
    {
        var uid = user.UserId;
        var a = await db.Accounts.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid);
        if (a is null) return Result<AccountDto>.NotFound();
        if (string.IsNullOrWhiteSpace(r.Name)) return Result<AccountDto>.Invalid(NameRequired);
        if (r.Type != a.Type && await db.Accounts.AnyAsync(x => x.UserId == uid && x.Type == r.Type))
            return Result<AccountDto>.Conflict($"You already have an {r.Type} account.");
        a.Type = r.Type; a.Name = r.Name.Trim(); a.Provider = r.Provider; a.OpenedOn = r.OpenedOn;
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
