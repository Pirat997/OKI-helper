# AGENTS.md — OKI Investments

Guidance for AI coding agents (Copilot, Claude, Cursor, etc.) and humans. Read this first. Keep it updated when you finish a feature (update "Status" and "Roadmap").
The full phased development plan (architecture, phases 0–11, decisions vs the PRD) lives in [docs/PLAN.md](docs/PLAN.md); keep both in sync.

## 1. Product
Personal, multi-user web app to manage Polish retirement/investment accounts: **IKE, IKZE and OKI** (OKI starts 2027-01-01). Users track stocks, ETFs and Polish treasury bonds, see near-live (delayed) prices for Warsaw (GPW) and USA, and (future) follow a **GEM (Global Equities Momentum)** strategy guide for OKI.
- Goal of the author: learn ASP.NET + React/TypeScript (works with Vue at work). Prefer clear, idiomatic code over clever abstractions.
- Local-only for now. **Do not deploy anything** unless asked. Future target: free/cheap single VPS or Fly.io with Docker + HTTPS.
- Not financial advice; show disclaimers on strategy features.
- **Git:** all commits belong to the GitHub repo **Pirat997/OKI-helper** (origin). Verify git remote -v points there before committing, and always ask the user before pushing.

## 2. Stack
| Layer | Tech |
|---|---|
| API | ASP.NET Core 10 minimal APIs, light Clean Architecture (`Oki.Domain` / `Oki.Application` / `Oki.Infrastructure` / `Oki.Api`), EF Core 10 + SQLite, ASP.NET Identity (core) + JWT bearer, Serilog (console + `logs/oki-.log`), ProblemDetails, roles (User/Admin), AES-256-GCM field encryption, audit log, rate limiting |
| Web | React 19 + TypeScript, Vite 8, React Router 7, TanStack Query 5, Recharts, Tailwind v4 (utilities only, no preflight yet), Vitest (`web/`) |
| Tests | xUnit: `tests/Oki.Domain.Tests` (pure calculators), `tests/Oki.Api.Tests` (`WebApplicationFactory`); Vitest in `web/` |
| Market data | Yahoo Finance unofficial chart endpoint behind `IQuoteProvider` (delayed, free, may break) |

Environment: Windows, PowerShell. .NET SDK 10, Node 22.

## 3. Run / test / build
```powershell
dotnet run --project src\Oki.Api      # API  http://localhost:5241 (creates/migrates src\Oki.Api\oki.db)
cd web; npm install; npm run dev      # Web  http://localhost:5173 (Vite proxies /api -> :5241)
dotnet test                           # 40+ tests, use temp SQLite DBs and a fake quote provider
cd web; npm run build                 # tsc + vite build (delete web\dist afterwards; it is git-ignored)
dotnet tool restore
dotnet dotnet-ef migrations add <Name> --project src/Oki.Infrastructure --startup-project src/Oki.Api -o Persistence/Migrations   # after changing entities
cd web; npm test                        # Vitest + Testing Library
```
Gotchas:
- `Encryption:Key` (base64 of 32 random bytes, env `Encryption__Key`) is required: startup fails without it. Only `appsettings.Development.json` ships a dev key. Losing/changing the key makes encrypted columns (e.g. `UserProfile.GrossSalary`) unreadable.
- Stop the running API before `dotnet test`/build (locked `Oki.Api.exe`).
- Never delete `oki.db` to "fix" things: it holds real user data. A JWT for a deleted user is rejected with 401.
- Don't use `Stop-Process -Name`; kill by PID.
- SSMS cannot open SQLite. Use DB Browser for SQLite / VS Code SQLite Viewer.

## 4. Repository layout
```
src/Oki.Domain/             Entities + enums (incl. UserProfile, AuditLog, `[Encrypted]` attribute, Roles), Portfolio/PortfolioCalculator (pure logic). No dependencies.
                            RetirementProjection, RetirementComparison and TreasuryBondCalculator contain pure PLN planning models.
src/Oki.Application/        Ports (IAppDbContext, IClock, ICurrentUser, IEncryptor, IAuditLog, IQuoteProvider + Quote/PricePoint), Result<T>,
                            services: AccountService, InstrumentService, TransactionService, MarketService (default market list),
                            ProfileService, AuditService, ValuationService (account/dashboard valuation, allocation, XIRR), RetirementComparisonService
src/Oki.Infrastructure/     Persistence/ (AppDbContext incl. [Encrypted] value converters, AppUser, DbInitializer, IdentitySeeder, AuditInterceptor,
                            AuditLogService, Migrations/), Security/AesGcmEncryptor, Quotes/YahooQuoteProvider
                            (cache: quote 1 min, history 10 min), SystemClock, DependencyInjection.AddInfrastructure
src/Oki.Api/                Composition root + HTTP only
  Program.cs                DI, Serilog, ProblemDetails/exception handler, auth (JWT), migrations on startup, endpoint mapping
  CurrentUser.cs            ICurrentUser from the JWT NameIdentifier claim
  Endpoints/                Thin endpoints calling Application services; ResultExtensions maps Result<T> -> HTTP
                            (Invalid 400, NotFound 404, Conflict 409 {error}, Forbidden 403 {error}, Unavailable 502); AuthEndpoints (Identity/JWT) lives here;
                            ProfileEndpoints, AdminEndpoints (Admin role only), DashboardEndpoints (/api/dashboard),
                            RetirementComparisonEndpoints (/api/public/retirement-compare)
tests/Oki.Domain.Tests/     PortfolioCalculatorTests, XirrCalculatorTests, RetirementComparisonTests
tests/Oki.Api.Tests/        ApiTests.cs (auth, accounts, instruments, market, error handling), TransactionTests.cs (API),
                            SecurityTests.cs (encryptor, roles, audit, profile, lockout, rate limit, startup), ValuationTests.cs,
                            RetirementComparisonApiTests
web/src/
  api.ts                    Typed fetch client, auth token in localStorage ("oki.auth"), 401 -> /login; retirement comparison types/client
  App.tsx                   Routes (public vs authenticated), including public /compare
  Layout.tsx                Sidebar layout (Tailwind utilities); Layout.test.tsx = Vitest + Testing Library example
  pages/                    HomePage, StockPage, LoginPage, DashboardPage, AccountsPage, AccountDetailPage, WatchlistPage, SettingsPage
                            RetirementPage (/retirement): contribution limits, retirement planners and treasury bond register
                            ComparePage (/compare): public seven-strategy retirement comparison, charts, print export and account guide
  content/retirementAccounts.ts
                            Single source for the public IKE/IKZE/OKI guide and glossary; rates/limits come from API assumptions
  InstrumentPicker.tsx      Searchable instrument combobox (filter/sort, scrollable) used by the transaction form and the Watchlist page
  style.css                 Tailwind v4 theme tokens (dark) + legacy global stylesheet (migrate to utilities gradually)
```
Dependency rule: Api -> Infrastructure -> Application -> Domain. Domain/Application never reference Identity or ASP.NET.
Services get the current user through `ICurrentUser`, never from `HttpContext`.

## 5. Domain rules & conventions
- **Ownership:** every account belongs to one user; all account/transaction queries filter by the JWT `NameIdentifier`. Non-owned resources return **404**, not 403.
- **Account types:** `IKE | IKZE | OKI | Brokerage | Cash`, each with a `Currency`. Only IKE/IKZE/OKI are capped at **one per user** via a filtered unique index (`AccountTypes.IsCappedToOne`); Brokerage/Cash allow multiple.
- **Instruments** are a shared catalog: any logged-in user can add, but only the creator (`CreatedByUserId`) or an Admin can edit/delete (else **403**); legacy rows without creator are admin-only. DTO has `canEdit`. Unique `(Symbol, Market)`; symbol/ISIN/currency upper-cased. Cannot delete an instrument used by transactions (409). `ProviderSymbol` (for quote lookups) defaults via `InstrumentService.DefaultProviderSymbol`: GPW -> `{symbol}.WA`, else unchanged; override for UCITS ETFs on other exchanges (e.g. `VWCE.DE`).
- **Transactions:** `Deposit | Withdrawal | Buy | Sell | Dividend | Fee | Interest | Tax | TransferIn | TransferOut | Split`.
  - Deposit/Withdrawal/Fee/Dividend/Interest/Tax/TransferIn/TransferOut use `Amount` (>0); Dividend requires an instrument.
  - Buy/Sell use `Quantity`, `Price`, `Commission`; `Amount` is stored as gross (qty*price). `Split` uses `Quantity` as the split ratio (no cash effect; averages cost per unit accordingly).
  - Cost method: **weighted average**. Buy commission is added to cost basis; sell commission reduces realized P/L.
  - Selling more than held (chronologically by date, then id) -> 409. Deleting **or editing** (`PUT`) a transaction that would make a later sell invalid -> 409. Positions are always **derived**, never stored.
  - Each transaction has `Currency` (defaults to its account's currency) and `FxRate` (defaults to 1) but these are **not yet applied** to any math — all amounts remain face value (Phase 3 will add real NBP-based conversion).
  - `GET .../transactions` is paginated and filterable (`page`, `pageSize`, `type`, `instrumentId`, `from`, `to`) and returns `{ items, total, page, pageSize }`.
- **Valuation (`ValuationService`):** per-account and whole-portfolio market value, unrealized P/L, allocation (by asset class/currency/region) and XIRR, using `IQuoteProvider` + `Instrument.ProviderSymbol`. If any held position lacks a quote, the aggregate `MarketValue`/`UnrealizedPnl` is `null` rather than a partial sum. XIRR is money-weighted (Newton-Raphson + bisection fallback) over external flows (Deposit/TransferIn/Withdrawal/TransferOut) to today's cash+market value; true time-weighted return needs persisted snapshots (Phase 3).
- **API style:** minimal APIs grouped under `/api/...`, `RequireAuthorization()` on private groups, validation via `Results.ValidationProblem` (400), conflicts via `Results.Conflict(new { error })`. Frontend `api.ts` surfaces `error` / validation messages.
- **Frontend style:** function components + hooks, TanStack Query for server state (invalidate query keys after mutations), no global state library, plain CSS classes. Keep API types in `api.ts` in sync with DTOs.
- **Auth:** password min 10 chars with upper, lower and digit; lockout 5 failures/15 min; JWT 24 h (`Jwt:ExpiryMinutes`, no refresh tokens yet) carrying role claims; key in `Jwt:Key` (dev default in appsettings.json — override via `Jwt__Key` env outside local use). Roles `User`/`Admin`: the first registered user is Admin (existing DBs: oldest user is promoted at startup). `/api/auth/*` is rate limited per IP (`RateLimiting:AuthPermitPerMinute`, default 10).
- **Encryption:** mark a property `[Encrypted]` (string/decimal) to store it AES-256-GCM encrypted (`v1:` key-version prefix). Never filter/aggregate encrypted columns in SQL.
- **Audit:** `AuditInterceptor` logs Added/Modified/Deleted domain entities (names/keys only, never values); auth events (Register, Login, LoginFailed, LoginBlocked) go through `IAuditLog`. Read via GET `/api/admin/audit-log` (Admin).
- **Migrations are mandatory** for any entity change; startup applies them automatically.
- **Tests:** add/extend tests with every feature. Use `ApiFactory` (temp DB, fake `IQuoteProvider`); never hit the network in tests.
- Comment only non-obvious code. Make surgical changes; don't refactor unrelated code.

## 6. API surface (current)
| Method & path | Auth | Notes |
|---|---|---|
| POST `/api/auth/register`, `/api/auth/login` | no | returns `{token,email,displayName}` |
| POST `/api/public/retirement-compare` | no | deterministic seven-strategy comparison; rate-limited per IP; stateless and does not log inputs |
| GET `/api/market/overview` | no | 19 default instruments (GPW/US stocks, ETFs incl. UCITS in EUR) with price, change, % |
| GET `/api/market/history/{symbol}?range=1m\|6m\|1y\|5y\|max` | no | only known default symbols (not an open proxy) |
| GET/POST `/api/accounts`, GET/PUT/DELETE `/api/accounts/{id}` | yes | |
| GET/POST `/api/instruments`, PUT/DELETE `/api/instruments/{id}` | yes | `?q=` search, `?type=` filter |
| GET `/api/instruments/search?q=` | yes | catalog (watchlist first) + Yahoo symbol search hits not yet in the catalog (`instrumentId` null) |
| POST `/api/instruments/import` | yes | import an external hit into the catalog (idempotent by provider symbol; currency from a live quote), optional `watch` |
| GET `/api/watchlist`, POST/DELETE `/api/watchlist/{instrumentId}` | yes | per-user watchlist with live prices |
| GET/POST/PUT `/api/accounts/{id}/transactions(/{txId})`, DELETE `.../transactions/{txId}` | yes | GET paginated/filterable: `?page=&pageSize=&type=&instrumentId=&from=&to=` -> `{items,total,page,pageSize}` |
| GET `/api/accounts/{id}/summary` | yes | cash, deposits, withdrawals, dividends, fees, interest, tax, transfers, realized P/L, positions |
| GET `/api/accounts/{id}/valuation` | yes | per-account market value, unrealized P/L, allocation, XIRR, positions with live quotes |
| GET `/api/dashboard` | yes | totals + per-account valuation, allocation (asset class/currency/region), XIRR, top movers |
| POST `/api/market/refresh` | yes | refresh the caller's price bars, NBP FX rates and daily snapshots (the worker does all users) |
| GET `/api/accounts/{id}/snapshots?days=` | yes | owned-account persisted value/cost/cash history (1–3650 days) |
| GET/PUT `/api/profile` | yes | base currency, locale, tax scale, gross salary (encrypted at rest) |
| GET `/api/admin/audit-log?take=` | Admin | latest audit entries |
| GET `/api/retirement/tax-years`, PUT `/api/admin/tax-years/{year}` | yes / Admin | read annual assumptions; create or replace a year's settings (rates are fractions, including `PitLinearRate`) |
| GET `/api/retirement/contributions?selfEmployed=` | yes | owned wrapper deposits in PLN by account/year; OKI limit is a provisional asset exemption, not a deposit quota |
| POST `/api/retirement/planners/{wrapper}/project` | yes | IKE, IKZE or OKI scenario; optional seed for Monte Carlo P10/P50/P90; persists encrypted inputs and outputs |
| GET `/api/retirement/runs`, GET `/api/retirement/runs/{id}` | yes | latest 100 own planner runs or one run with its original assumptions and result |
| POST `/api/treasury-bonds/calculate` | yes | gross PLN valuation and projected calendar for supplied bond terms and `asOf` date |
| GET/POST `/api/treasury-bonds/holdings`, GET/PUT/DELETE `/api/treasury-bonds/holdings/{id}` | yes | manual holdings in owned IKE/IKZE accounts; GET accepts `?asOf=` |

Default market list lives in `Endpoints/MarketEndpoints.cs` (`Defaults`, with Yahoo symbols like `PKN.WA`, `VWCE.DE`).

## 7. Status
Done:
- [x] Phase 7: retirement hub with configurable yearly tax rules, deposit warnings and history, after-tax projections vs brokerage, and a six-series treasury bond register with maturity/coupon calendars.
- [x] Phase 9a: public IKE/IKZE/OKI comparison API and web page, charts, print export, account guide and tests.
- [x] Scaffold (API + React/TS + SQLite + tests), dark theme
- [x] Multi-user register/login (JWT), reject tokens of deleted users
- [x] Accounts CRUD (IKE/IKZE/OKI)
- [x] Instruments catalog CRUD
- [x] Public home page with live-ish quotes (GPW, US stocks, popular ETFs) and per-symbol price history chart
- [x] Transactions + positions + average cost + account summary page
- [x] EF Core migrations with baseline for legacy DBs
- [x] Phase 1: roles (first user Admin), AES-256-GCM encryptor + `[Encrypted]`, audit log, auth rate limiting + password policy + lockout, user profile/settings, instrument edit restrictions
- [x] Phase 0: Domain/Application/Infrastructure split, Serilog, ProblemDetails, IClock/ICurrentUser, Tailwind v4 sidebar layout, Vitest
- [x] Phase 2: Brokerage/Cash account types, account currency, transaction currency+FxRate (stored, not yet applied), new tx types (Interest/Tax/TransferIn/TransferOut/Split), editable transactions (PUT) with oversell re-validation, paginated/filterable transaction list, `Instrument.ProviderSymbol`, `ValuationService` (market value, unrealized P/L, allocation, XIRR) + `/api/dashboard`, web Dashboard page
- [x] Watchlist: `WatchlistItem` (per user) over the shared catalog, Yahoo symbol search (`ISymbolSearch`), import endpoint, `InstrumentPicker` in the transaction form, Instruments tab reworked into Watchlist (`/instruments` redirects)
- [x] Phase 3: persisted `PriceBar`/`FxRate`/`PortfolioSnapshot` entities and migration, Yahoo+Stooq quote fallback, NBP FX provider, 24-hour refresh worker, manual `/api/market/refresh`, account snapshot history API/chart, PLN FX conversion in valuation

## 8. Roadmap (suggested order)
See [docs/PLAN.md](docs/PLAN.md) for the authoritative phased plan; the list below is the original short roadmap.
Phase 9a is complete: the backend and public comparison experience are implemented.
1. **Persisted snapshot/TWR quality:** backfill better historical data, add complete snapshot charts, and implement true time-weighted return (TWR); improve FX fallback/transaction-date FX history.
2. **Yearly limits (implemented):** review tax-year settings annually; verify OKI legislation before relying on any scenario.
3. **Polish treasury bonds (implemented):** manual terms and holdings; possible follow-up: historical issue terms and index feeds.
4. **GEM guide for OKI:** monthly 12-month momentum of US equities vs ex-US equities vs bonds/T-bills (configurable tickers, UCITS equivalents available in Poland), current signal, rebalance suggestion vs holdings, signal history, disclaimer.
5. **Quality:** CSV import/export, persisted price/account-balance snapshots + portfolio value chart, true time-weighted return (TWR), i18n (PL/EN), responsive/PWA.
6. **Quote provider hardening:** background refresh + persistent price cache; alternate providers (Stooq, Twelve Data) behind `IQuoteProvider`; handle provider outages gracefully.
7. **Deployment (only when asked):** multi-stage Dockerfile (API serves built SPA from `web/dist`), Caddy for HTTPS, SQLite on a persistent volume + nightly backup, GitHub Actions CI/CD, strong `Jwt__Key` from env, CORS locked down.

## 9. Known limitations / decisions
- Projections freeze the starting year's nominal rules and begin with zero capital. The public comparison treats gross salary as PIT-taxable income; linear-regime IKZE relief is the configured linear rate times contribution, and early withdrawal is taxed on the PIT scale separately. Health-contribution and ZUS effects are ignored. The 2027 seed carries forward IKE/IKZE values; its OKI asset exemption and annual levy are unverified assumptions. Review settings every year.
- Contribution history reflects edited/deleted deposits at their recorded PLN exchange rate. Withdrawals and transfers do not restore quota; deposit warnings are advisory, not posting restrictions.
- Treasury bonds use a separate PLN register, not ledger transactions or dashboard assets. Calendar and redemption amounts are gross estimates using the entered issue terms, a constant CPI/reference-rate assumption and no business-day adjustment.
- Yahoo endpoint is unofficial and may rate-limit or change; quotes are delayed and cached 1 min.
- FX rates come from NBP Table A and are persisted; missing historical/rate data falls back to `1`/current transaction `FxRate` rather than silently manufacturing an exact historical conversion. True TWR still needs complete snapshot/backfill history.
- XIRR is money-weighted (external flows to today's value), not a true time-weighted return; TWR needs persisted daily snapshots (planned).
- Instrument catalog is shared; edits restricted to creator/Admin.
- Role claims live in the JWT until it expires (24 h); a demoted admin keeps access until then. No refresh tokens.
- Auth and public-comparison rate limits are per remote IP (public comparison defaults to 30 requests/minute); behind a reverse proxy configure forwarded headers first.
- JWT stored in `localStorage` (simple; revisit if exposed publicly).
- Single SQLite file; fine for personal use.
- Migration snapshot entity names were renamed in Phase 0 (`Oki.Domain.*`, `Oki.Infrastructure.Persistence.AppUser`); migration IDs are unchanged. Tailwind preflight is not enabled yet, so legacy CSS and utilities coexist.
- Valuations are PLN-based using the latest NBP rate (cost basis too); realized P/L is in the instrument currency; positions without a known rate are left unvalued. Market reads are live-first with persisted-bar fallback. TWR is still deferred.
