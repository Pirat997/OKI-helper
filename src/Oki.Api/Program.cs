using System.Text;
using System.Threading.RateLimiting;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.RateLimiting;
using Oki.Api;
using Oki.Api.Endpoints;
using Oki.Application;
using Oki.Application.Quotes;
using Oki.Domain;
using Oki.Infrastructure;
using Oki.Infrastructure.Persistence;
using Oki.Infrastructure.Quotes;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, services, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("logs/oki-.log", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14));

// Fails fast when Encryption:Key is missing; only appsettings.Development.json ships a dev key.
builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("Default"), builder.Configuration["Encryption:Key"]);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<InstrumentService>();
builder.Services.AddScoped<TransactionService>();
builder.Services.AddScoped<MarketService>();
builder.Services.AddScoped<ValuationService>();
builder.Services.AddScoped<ProfileService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<MarketDataService>();
builder.Services.AddScoped<WatchlistService>();
builder.Services.AddScoped<TreasuryBondService>();
builder.Services.AddScoped<RetirementLimitsService>();
builder.Services.AddScoped<RetirementPlannerService>();
builder.Services.AddScoped<IkeIkzeComparisonService>();
builder.Services.AddScoped<GemService>();
builder.Services.AddScoped<GemMarketHistory>();
builder.Services.AddScoped<PublicGemService>();
// Binding failures should return 400, including when the development exception handler is active.
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
builder.Services.AddHostedService<MarketDataRefreshWorker>();
builder.Services.AddProblemDetails();

builder.Services.AddIdentityCore<AppUser>(o =>
{
    o.User.RequireUniqueEmail = true;
    o.Password.RequiredLength = 10;
    o.Password.RequireDigit = true;
    o.Password.RequireLowercase = true;
    o.Password.RequireUppercase = true;
    o.Password.RequireNonAlphanumeric = false;
    o.Lockout.MaxFailedAccessAttempts = 5;
    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
}).AddRoles<IdentityRole>().AddEntityFrameworkStores<AppDbContext>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.Events = new JwtBearerEvents
        {
            // A valid token for a deleted user (e.g. after the DB was recreated) must not be accepted.
            OnTokenValidated = async ctx =>
            {
                var id = ctx.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                if (id is null || !await db.Users.AnyAsync(u => u.Id == id))
                    ctx.Fail("User no longer exists.");
            },
        };
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Issuer"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!)),
        };
    });
builder.Services.AddAuthorizationBuilder().AddPolicy(Roles.Admin, p => p.RequireRole(Roles.Admin));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Per client IP. Behind a reverse proxy, configure forwarded headers first so this sees the real IP.
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("RateLimiting:AuthPermitPerMinute", 10),
            Window = TimeSpan.FromMinutes(1),
        }));
    o.AddPolicy("public", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("RateLimiting:PublicPermitPerMinute", 30),
            Window = TimeSpan.FromMinutes(1),
        }));
});

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<YahooQuoteProvider>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(10);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
});
builder.Services.AddHttpClient<StooqQuoteProvider>(c => c.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddScoped<IQuoteProvider, CompositeQuoteProvider>();
builder.Services.AddHttpClient<NbpFxProvider>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(10);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("OKI-Helper/1.0");
});
builder.Services.AddScoped<IFxProvider>(sp => sp.GetRequiredService<NbpFxProvider>());
builder.Services.AddHttpClient<YahooSymbolSearch>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(10);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
});
builder.Services.AddScoped<ISymbolSearch>(sp => sp.GetRequiredService<YahooSymbolSearch>());

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().MigrateWithBaselineAsync();
    await IdentitySeeder.SeedAsync(scope.ServiceProvider);
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (app.Environment.IsDevelopment()) app.MapOpenApi();

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapAuth();
app.MapAccounts();
app.MapInstruments();
app.MapTransactions();
app.MapMarket();
app.MapDashboard();
app.MapProfile();
app.MapAdmin();
app.MapMarketData();
app.MapWatchlist();
app.MapTreasuryBonds();
app.MapRetirementLimits();
app.MapRetirementPlanners();
app.MapIkeIkzeComparison();
app.MapGem();

app.Run();

public partial class Program;
