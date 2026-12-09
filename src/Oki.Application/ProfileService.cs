using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Oki.Domain;

namespace Oki.Application;

public record ProfileDto(string BaseCurrency, string Locale, TaxScale TaxScale, decimal? GrossSalary);
public record ProfileRequest(string BaseCurrency, string Locale, TaxScale TaxScale, decimal? GrossSalary);

public partial class ProfileService(IAppDbContext db, ICurrentUser user)
{
    [GeneratedRegex("^[a-z]{2}(-[A-Z]{2})?$")]
    private static partial Regex LocaleRegex();

    private static ProfileDto ToDto(UserProfile p) => new(p.BaseCurrency, p.Locale, p.TaxScale, p.GrossSalary);

    public async Task<ProfileDto> GetAsync()
    {
        var p = await db.Profiles.FirstOrDefaultAsync(x => x.UserId == user.UserId);
        return ToDto(p ?? new UserProfile());
    }

    public async Task<Result<ProfileDto>> UpdateAsync(ProfileRequest r)
    {
        var errors = new Dictionary<string, string[]>();
        var currency = r.BaseCurrency?.Trim().ToUpperInvariant() ?? "";
        if (currency.Length != 3) errors["baseCurrency"] = ["Currency must be a 3-letter code"];
        if (!Enum.IsDefined(r.TaxScale)) errors["taxScale"] = ["Unknown tax scale"];
        if (r.GrossSalary is < 0) errors["grossSalary"] = ["Salary can't be negative"];
        if (r.Locale is null || !LocaleRegex().IsMatch(r.Locale)) errors["locale"] = ["Locale must look like 'pl' or 'en-GB'"];
        if (errors.Count > 0) return Result<ProfileDto>.Invalid(errors);

        var p = await db.Profiles.FirstOrDefaultAsync(x => x.UserId == user.UserId);
        if (p is null)
        {
            p = new UserProfile { UserId = user.UserId };
            db.Profiles.Add(p);
        }
        p.BaseCurrency = currency; p.Locale = r.Locale!; p.TaxScale = r.TaxScale; p.GrossSalary = r.GrossSalary;
        await db.SaveChangesAsync();
        return Result<ProfileDto>.Ok(ToDto(p));
    }
}
