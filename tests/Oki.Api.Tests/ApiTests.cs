using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Oki.Application.Quotes;

namespace Oki.Api.Tests;

public class FakeQuotes : IQuoteProvider
{
    public Task<Quote?> GetQuoteAsync(string s, CancellationToken ct = default) =>
        Task.FromResult<Quote?>(s == "AAPL" ? null : new Quote(s, s, "USD", 110m, 100m, null));

    public Task<IReadOnlyList<PricePoint>?> GetHistoryAsync(string s, string range, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PricePoint>?>([new(new DateOnly(2026, 1, 1), 100m), new(new DateOnly(2026, 1, 2), 101m)]);
}

public class FakeSearch : ISymbolSearch
{
    public Task<IReadOnlyList<SymbolMatch>> SearchAsync(string q, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<SymbolMatch>>(q.Contains("vwce", StringComparison.OrdinalIgnoreCase)
            ? [new SymbolMatch("VWCE.DE", "VWCE", "Vanguard FTSE All-World UCITS", "XETRA", "Other", "ETF", "EUR")]
            : q.Contains("zzz", StringComparison.OrdinalIgnoreCase)
            ? [new SymbolMatch("ZZZ.DE", "ZZZ", "Zzz Fund", "XETRA", "Other", "ETF", "EUR")]
            : []);
}

public class FakeFx : IFxProvider
{
    public Task<IReadOnlyList<FxQuote>> GetRatesAsync(DateOnly date, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<FxQuote>>([new FxQuote("PLN", 1m), new FxQuote("USD", 4m), new FxQuote("EUR", 4.5m)]);
}

public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _db = Path.Combine(Path.GetTempPath(), $"oki-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={_db}");
        builder.UseSetting("RateLimiting:AuthPermitPerMinute", "1000");
        builder.UseSetting("MarketData:RefreshEnabled", "false");
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<Oki.Application.Quotes.IQuoteProvider>();
            s.AddSingleton<Oki.Application.Quotes.IQuoteProvider, FakeQuotes>();
            s.RemoveAll<Oki.Application.Quotes.ISymbolSearch>();
            s.AddSingleton<Oki.Application.Quotes.ISymbolSearch, FakeSearch>();
            s.RemoveAll<Oki.Application.Quotes.IFxProvider>();
            s.AddSingleton<Oki.Application.Quotes.IFxProvider, FakeFx>();
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { File.Delete(_db); } catch { }
    }

    public async Task<HttpClient> LoginAsync(string email)
    {
        var c = CreateClient();
        var res = await c.PostAsJsonAsync("/api/auth/register", new { email, password = "Passw0rd!x", displayName = "T" });
        res.EnsureSuccessStatusCode();
        var auth = await res.Content.ReadFromJsonAsync<AuthDto>();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        return c;
    }

    public record AuthDto(string Token, string Email, string? DisplayName, List<string> Roles);
}

public class ApiTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Market_overview_is_public_and_tolerates_missing_quotes()
    {
        var res = await f.CreateClient().GetAsync("/api/market/overview");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var items = await res.Content.ReadFromJsonAsync<List<MarketItem>>();
        Assert.Contains(items!, i => i.Market == "GPW" && i.Price == 110m && i.ChangePercent == 10m);
        Assert.Contains(items!, i => i.Market == "US");
        Assert.Contains(items!, i => i.Symbol == "AAPL" && i.Price is null);
    }

    [Fact]
    public async Task Market_history_returns_points_and_validates_input()
    {
        var c = f.CreateClient();
        var res = await c.GetAsync("/api/market/history/pkn?range=1m");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("\"points\"", await res.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/market/history/EVIL")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/market/history/PKN?range=zz")).StatusCode);
    }

    [Fact]
    public async Task Market_overview_includes_etfs()
    {
        var items = await f.CreateClient().GetFromJsonAsync<List<MarketItem>>("/api/market/overview");
        Assert.Contains(items!, i => i.Symbol == "VWCE");
    }

    [Fact]
    public async Task Unauthenticated_requests_are_rejected()
    {
        var res = await f.CreateClient().GetAsync("/api/accounts");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Token_of_deleted_user_is_rejected()
    {
        var c = await f.LoginAsync("gone@test.pl");
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Oki.Infrastructure.Persistence.AppDbContext>();
            db.Users.RemoveRange(db.Users.Where(u => u.Email == "gone@test.pl"));
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/accounts", new { type = "IKE", name = "x" })).StatusCode);
    }

    [Fact]
    public async Task Login_with_wrong_password_fails()
    {
        await f.LoginAsync("a@test.pl");
        var res = await f.CreateClient().PostAsJsonAsync("/api/auth/login", new { email = "a@test.pl", password = "wrong" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Duplicate_registration_fails()
    {
        await f.LoginAsync("dup@test.pl");
        var res = await f.CreateClient().PostAsJsonAsync("/api/auth/register", new { email = "dup@test.pl", password = "Passw0rd!x" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Accounts_are_isolated_per_user_and_unique_per_type()
    {
        var u1 = await f.LoginAsync("u1@test.pl");
        var u2 = await f.LoginAsync("u2@test.pl");

        var created = await u1.PostAsJsonAsync("/api/accounts", new { type = "IKE", name = "My IKE", provider = "XTB" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var dto = await created.Content.ReadFromJsonAsync<AccountDto>();

        Assert.Equal(HttpStatusCode.Conflict, (await u1.PostAsJsonAsync("/api/accounts", new { type = "IKE", name = "Another" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await u2.PostAsJsonAsync("/api/accounts", new { type = "IKE", name = "Other IKE" })).StatusCode);

        var list = await u2.GetFromJsonAsync<List<AccountDto>>("/api/accounts");
        Assert.Single(list!);
        Assert.Equal("Other IKE", list![0].Name);

        Assert.Equal(HttpStatusCode.NotFound, (await u2.GetAsync($"/api/accounts/{dto!.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await u2.DeleteAsync($"/api/accounts/{dto.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await u1.DeleteAsync($"/api/accounts/{dto.Id}")).StatusCode);
    }

    [Fact]
    public async Task Instruments_crud_and_uniqueness()
    {
        var c = await f.LoginAsync("inst@test.pl");
        var body = new { symbol = "cdr", name = "CD Projekt", market = "GPW", type = "Stock", currency = "pln" };
        var res = await c.PostAsJsonAsync("/api/instruments", body);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var dto = await res.Content.ReadFromJsonAsync<InstrumentDto>();
        Assert.Equal("CDR", dto!.Symbol);
        Assert.Equal("PLN", dto.Currency);

        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/instruments", body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/instruments", new { symbol = "", name = "x", market = "US", type = "ETF", currency = "USD" })).StatusCode);

        var found = await c.GetFromJsonAsync<List<InstrumentDto>>("/api/instruments?q=cd");
        Assert.Single(found!);

        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/instruments/{dto.Id}")).StatusCode);
    }

    private record MarketItem(string Symbol, string Market, decimal? Price, decimal? ChangePercent);
    private record AccountDto(int Id, string Type, string Name, string? Provider);
    private record InstrumentDto(int Id, string Symbol, string Name, string? Isin, string Market, string Type, string Currency);
}





public class ThrowingQuotes : IQuoteProvider
{
    public Task<Quote?> GetQuoteAsync(string s, CancellationToken ct = default) => throw new InvalidCastException("boom");
    public Task<IReadOnlyList<PricePoint>?> GetHistoryAsync(string s, string range, CancellationToken ct = default) => throw new InvalidCastException("boom");
}

public class ErrorHandlingTests
{
    [Fact]
    public async Task Unhandled_exceptions_become_problem_details()
    {
        using var factory = new ApiFactory().WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IQuoteProvider>();
            s.AddSingleton<IQuoteProvider, ThrowingQuotes>();
        }));
        var res = await factory.CreateClient().GetAsync("/api/market/overview");
        Assert.Equal(HttpStatusCode.InternalServerError, res.StatusCode);
        Assert.Equal("application/problem+json", res.Content.Headers.ContentType?.MediaType);
    }
}
