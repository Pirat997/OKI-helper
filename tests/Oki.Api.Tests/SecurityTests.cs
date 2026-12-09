using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Oki.Application;
using Oki.Infrastructure.Persistence;
using Oki.Infrastructure.Security;

namespace Oki.Api.Tests;

public class EncryptorTests
{
    private static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    [Fact]
    public void Round_trips_and_uses_random_nonce_and_version_prefix()
    {
        var enc = new AesGcmEncryptor(NewKey());
        var a = enc.Encrypt("12345.67");
        var b = enc.Encrypt("12345.67");
        Assert.NotEqual(a, b);
        Assert.StartsWith("v1:", a);
        Assert.Equal("12345.67", enc.Decrypt(a));
    }

    [Fact]
    public void Tampered_or_foreign_ciphertext_is_rejected()
    {
        var enc = new AesGcmEncryptor(NewKey());
        var ct = enc.Encrypt("secret");
        Assert.ThrowsAny<CryptographicException>(() => new AesGcmEncryptor(NewKey()).Decrypt(ct));
        var tampered = ct[..^2] + (ct.EndsWith("AA") ? "BB" : "AA");
        Assert.ThrowsAny<Exception>(() => enc.Decrypt(tampered));
        Assert.Throws<CryptographicException>(() => enc.Decrypt("v9:abcd"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64!")]
    [InlineData("c2hvcnQ=")]
    public void Invalid_key_fails_fast(string? key) =>
        Assert.Throws<InvalidOperationException>(() => new AesGcmEncryptor(key));
}

// The first user registered in this fixture's DB (alice) is the admin; bob is a regular user.
public class SecurityFactory : ApiFactory
{
    public Lazy<Task<(HttpClient Admin, HttpClient Bob)>> Users { get; }

    public SecurityFactory() =>
        Users = new(async () => (await LoginAsync("alice-admin@test.pl"), await LoginAsync("bob-user@test.pl")));
}

public class SecurityApiTests : IClassFixture<SecurityFactory>
{
    private readonly SecurityFactory _f;
    public SecurityApiTests(SecurityFactory f) => _f = f;

    private record Profile(string BaseCurrency, string Locale, string TaxScale, decimal? GrossSalary);
    private record Audit(int Id, string? UserId, string Action, string? EntityType, string? EntityId, string? Details);
    private record Inst(int Id, bool CanEdit);

    private static readonly object InstrumentBody = new { symbol = "SECX", name = "Sec X", market = "GPW", type = "Stock", currency = "PLN" };

    private Task<(HttpClient Admin, HttpClient Bob)> UsersAsync() => _f.Users.Value;

    [Fact]
    public async Task First_user_is_admin_and_others_are_not()
    {
        var (admin, bob) = await UsersAsync();
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/admin/audit-log")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await bob.GetAsync("/api/admin/audit-log")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _f.CreateClient().GetAsync("/api/admin/audit-log")).StatusCode);
    }

    [Fact]
    public async Task Instrument_edits_are_limited_to_creator_or_admin()
    {
        var (admin, bob) = await UsersAsync();
        var carol = await _f.LoginAsync("carol-user@test.pl");
        var res = await bob.PostAsJsonAsync("/api/instruments", InstrumentBody);
        var created = (await res.Content.ReadFromJsonAsync<Inst>())!;
        Assert.True(created.CanEdit);

        var update = new { symbol = "SECX", name = "Renamed", market = "GPW", type = "Stock", currency = "PLN" };
        Assert.Equal(HttpStatusCode.Forbidden, (await carol.PutAsJsonAsync($"/api/instruments/{created.Id}", update)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await carol.DeleteAsync($"/api/instruments/{created.Id}")).StatusCode);
        var list = await carol.GetFromJsonAsync<List<Inst>>("/api/instruments");
        Assert.False(list!.Single(i => i.Id == created.Id).CanEdit);

        Assert.Equal(HttpStatusCode.OK, (await bob.PutAsJsonAsync($"/api/instruments/{created.Id}", update)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/instruments/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task Profile_defaults_validation_and_encrypted_salary()
    {
        var bob = await _f.LoginAsync("profile-defaults@test.pl");
        var p = await bob.GetFromJsonAsync<Profile>("/api/profile");
        Assert.Equal("PLN", p!.BaseCurrency);
        Assert.Null(p.GrossSalary);

        Assert.Equal(HttpStatusCode.BadRequest, (await bob.PutAsJsonAsync("/api/profile",
            new { baseCurrency = "ZL", locale = "pl", taxScale = "Linear", grossSalary = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await bob.PutAsJsonAsync("/api/profile",
            new { baseCurrency = "PLN", locale = "pl", taxScale = "Linear", grossSalary = -5 })).StatusCode);

        var ok = await bob.PutAsJsonAsync("/api/profile", new { baseCurrency = "eur", locale = "en-GB", taxScale = "Linear", grossSalary = 123456.78 });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var saved = await bob.GetFromJsonAsync<Profile>("/api/profile");
        Assert.Equal(new Profile("EUR", "en-GB", "Linear", 123456.78m), saved);

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var raw = (await db.Database.SqlQueryRaw<string>("SELECT GrossSalary AS Value FROM Profiles WHERE GrossSalary IS NOT NULL").ToListAsync()).Last();
        Assert.StartsWith("v1:", raw);
        Assert.DoesNotContain("123456", raw);
    }

    [Fact]
    public async Task Profiles_are_isolated_between_users()
    {
        var (_, bob) = await UsersAsync();
        var dave = await _f.LoginAsync("dave-user@test.pl");
        await bob.PutAsJsonAsync("/api/profile", new { baseCurrency = "PLN", locale = "pl", taxScale = "Progressive", grossSalary = 99000 });
        var other = await dave.GetFromJsonAsync<Profile>("/api/profile");
        Assert.Null(other!.GrossSalary);
    }

    [Fact]
    public async Task Audit_log_records_auth_events_and_changes_without_values()
    {
        var (admin, bob) = await UsersAsync();
        await bob.PostAsJsonAsync("/api/accounts", new { type = "IKZE", name = "Secret account name" });
        await bob.PutAsJsonAsync("/api/profile", new { baseCurrency = "PLN", locale = "pl", taxScale = "Linear", grossSalary = 1 });
        await bob.PutAsJsonAsync("/api/profile", new { baseCurrency = "PLN", locale = "pl", taxScale = "Linear", grossSalary = 777777 });
        await _f.CreateClient().PostAsJsonAsync("/api/auth/login", new { email = "bob-user@test.pl", password = "wrong-password" });

        var log = await admin.GetFromJsonAsync<List<Audit>>("/api/admin/audit-log?take=500");
        Assert.Contains(log!, a => a.Action == "Register");
        Assert.Contains(log!, a => a.Action == "LoginFailed");
        Assert.Contains(log!, a => a.Action == "Added" && a.EntityType == "InvestmentAccount" && a.EntityId is not null);
        Assert.Contains(log!, a => a.Action == "Modified" && a.EntityType == "UserProfile" && a.Details!.Contains("GrossSalary"));
        Assert.DoesNotContain(log!, a => (a.Details ?? "").Contains("777777") || (a.Details ?? "").Contains("Secret account"));
    }

    [Theory]
    [InlineData("short1A")]
    [InlineData("alllowercase123")]
    [InlineData("ALLUPPERCASE123")]
    [InlineData("NoDigitsHereAtAll")]
    public async Task Weak_passwords_are_rejected(string password)
    {
        var res = await _f.CreateClient().PostAsJsonAsync("/api/auth/register", new { email = $"{Guid.NewGuid():N}@test.pl", password });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Account_is_locked_after_repeated_failures()
    {
        await _f.LoginAsync("lock@test.pl");
        var c = _f.CreateClient();
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/login", new { email = "lock@test.pl", password = "bad" })).StatusCode);
        // Even the right password is refused while locked out.
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/login", new { email = "lock@test.pl", password = "Passw0rd!x" })).StatusCode);
    }
}

public class RateLimitTests
{
    [Fact]
    public async Task Auth_endpoints_are_rate_limited_but_other_endpoints_are_not()
    {
        using var factory = new ApiFactory().WithWebHostBuilder(b => b.UseSetting("RateLimiting:AuthPermitPerMinute", "3"));
        var c = factory.CreateClient();
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/login", new { email = "x@test.pl", password = "bad" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await c.PostAsJsonAsync("/api/auth/login", new { email = "x@test.pl", password = "bad" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/market/overview")).StatusCode);
    }
}

public class StartupTests
{
    [Fact]
    public void Missing_encryption_key_fails_startup()
    {
        using var factory = new ApiFactory().WithWebHostBuilder(b => b.UseSetting("Encryption:Key", ""));
        Assert.ThrowsAny<Exception>(() => factory.CreateClient());
    }
}

public class AdminSeedingTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Oldest_existing_user_is_promoted_to_admin_when_none_exists()
    {
        using var scope = f.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<AppUser>>();
        var legacy = new AppUser { UserName = "legacy@test.pl", Email = "legacy@test.pl" };
        Assert.True((await users.CreateAsync(legacy, "Passw0rd!x")).Succeeded);
        Assert.False(await users.IsInRoleAsync(legacy, "Admin"));

        await IdentitySeeder.SeedAsync(scope.ServiceProvider);

        Assert.True(await users.IsInRoleAsync(legacy, "Admin"));
    }
}
