# OKI Investments → Personal Finance, Investment & Retirement Platform — Development Plan

## Problem

The PRD (`Professional_Finance_Platform_Specification.docx`) describes a full wealth platform (portfolio, market data, XTB import,
GEM, Discord alerts, IKE/IKZE/OKI planners, net worth, goals, tax optimization, AI). The repo (see `AGENTS.md`) already has a
working base: .NET 10 minimal API + EF Core/SQLite + Identity/JWT, React 19 + TanStack Query + Recharts, accounts (IKE/IKZE/OKI),
instrument catalog, transactions with weighted-average cost, Yahoo quotes, 13+ tests.

## Phase status

Update this table when a phase starts/finishes (`todo` → `in progress` → `done`). Dependencies must be `done` first.

| Phase | Title                                              | Depends on | Status |
| ----- | -------------------------------------------------- | ---------- | ------ |
| 0     | Architecture & tooling foundation                  | –          | done   |
| 1     | Foundation & security                              | 0          | done   |
| 2     | Portfolio management                               | 1          | done   |
| 3     | Market data & FX                                   | 2          | done   |
| 4     | XTB import                                         | 3          | todo   |
| 5     | GEM strategy engine                                | 3          | todo   |
| 6     | Discord notifications                              | 5          | todo   |
| 7     | Retirement modules (IKZE/IKE/OKI) + bonds          | 1, 2       | done   |
| 8     | Net worth & goals                                  | 3          | todo   |
| 9a    | Public IKZE/IKE/OKI comparison (backend, then web) | 7          | in progress |
| 9     | Retirement & tax optimization (rest)               | 7, 9a      | todo   |
| 10    | AI assistant (outline only – design before coding) | 9          | todo   |
| 11    | Deployment (only when explicitly asked)            | 9          | todo   |

## Executing a phase (rules for agents – keep token usage low)

1. Read `AGENTS.md`, then **only** the "Cross-cutting concerns" section and the section of the phase you are doing. Don't read other phases.
2. Inspect only the files you need for the phase (use the repository layout in `AGENTS.md`); don't explore the whole repo.
3. Set the phase to `in progress` in the table above. Work in small steps; build and run `dotnet test` (and `npm run build` for web changes) after each meaningful step.
4. Definition of done: phase scope implemented, migrations added for entity changes, tests added and green, web builds,
   `AGENTS.md` updated (layout, API surface, Status, Known limitations), phase marked `done` here.
5. Commit with a message like `Phase N: <title>`, then **stop**. Don't start the next phase in the same session.
6. If the scope is unclear or a decision would change this plan, ask the user and record the decision in this file.

Starter prompt for a new session (replace N):

> Implement Phase N from docs/PLAN.md following the "Executing a phase" rules.

## Decisions (confirmed with user)

| Topic       | PRD says                              | Decision                                                                                                                   |
| ----------- | ------------------------------------- | -------------------------------------------------------------------------------------------------------------------------- |
| Frontend    | Vue 3 + Pinia + Tailwind + ApexCharts | **Keep React 19** + TanStack Query + Recharts; **add Tailwind v4** gradually                                               |
| Backend     | ASP.NET Core 9, Clean Architecture    | **.NET 10**, **light Clean Architecture**: `Oki.Domain` / `Oki.Application` / `Oki.Infrastructure` / `Oki.Api`             |
| Users       | single investor, multi-user later     | **Keep multi-user** with strict per-user isolation (404 on foreign data)                                                   |
| Accounts    | IKE/IKZE/OKI + brokerage + cash       | Add **Brokerage** (taxable) + **Cash/Savings**; IKE/IKZE/OKI stay **one per user** (legal rule), Brokerage/Cash allow many |
| DB          | SQLite → PostgreSQL                   | SQLite now; keep code provider-agnostic; Postgres at deployment phase                                                      |
| AI          | v2                                    | High-level outline only (Phase 10)                                                                                         |
| Phase order | Import (3) before Market data (4)     | **Swap**: persisted prices + FX are needed by valuation, import matching, snapshots and GEM                                |

## Phase 1 decisions

- Instrument edits: creator **or** Admin; legacy instruments (no creator) are Admin-only. Non-permitted edit -> 403.
- First registered user is Admin; on existing DBs the oldest user is promoted at startup.
- JWT lifetime shortened to 24 h (configurable); refresh tokens deferred. Password policy: 10+ chars, upper/lower/digit; lockout after 5 failures.
- Encryption key: `Encryption:Key` base64(32 bytes), required everywhere (dev key only in appsettings.Development.json); ciphertext prefixed `v1:`.

## Target architecture

```
src/
  Oki.Domain/          Entities, enums, value objects, pure calculators (portfolio, GEM math, tax math, bonds). No deps.
  Oki.Application/     Use-case services, DTOs, validation, ports: IAppDbContext, IQuoteProvider, IFxProvider,
                       INotifier, IClock, ICurrentUser, IEncryptor, IAuditLog. References Domain (+ EF Core abstractions only).
  Oki.Infrastructure/  AppDbContext + migrations, Yahoo/Stooq/NBP clients, Discord notifier, AES-256-GCM encryptor,
                       XTB parser, background jobs (hosted services), audit interceptor.
  Oki.Api/             Minimal-API endpoints, auth/JWT, DI composition root, rate limiting, ProblemDetails, OpenAPI.
tests/
  Oki.Domain.Tests/    Fast unit tests of pure calculators (portfolio, GEM, IKZE/IKE/OKI, bonds, tax optimizer).
  Oki.Api.Tests/       Integration tests (WebApplicationFactory, temp SQLite, fakes for all network ports).
web/                   React 19 + TS + Vite + TanStack Query + Recharts + Tailwind v4 (+ Vitest)
```

Rules carried over from AGENTS.md: migrations mandatory, positions derived (never stored), no network in tests, never delete
`oki.db` (back it up before the restructure), comment only non-obvious code, disclaimers on strategy/tax features.

## Cross-cutting concerns (apply in every phase)

- **Auditability:** every calculation that produces a recommendation/projection stores its inputs + version + result
  (`CalculationRun` table: type, userId, inputJson, outputJson, engineVersion, createdAt). Prices/FX/snapshots are persisted so
  results are reproducible.
- **Security:** AES-256-GCM for sensitive fields (salary, manual balances, liabilities, webhook URLs) via EF value converter;
  key from env `Encryption__Key` (dev key only in Development); key-version prefix to allow rotation. Encrypted columns are never
  filtered/aggregated in SQL. Audit log for auth + data mutations.
- **Config not constants:** yearly limits (IKE/IKZE/OKI), tax brackets, Belka rate, IKZE flat withdrawal tax, OKI rules → seeded,
  editable `TaxYearConfig` rows (values must be verified by the user each year; OKI legal details still unverified).
- **Money:** `decimal` everywhere; store currency per amount; PLN base currency for aggregation via NBP rates.
- **Tests + docs:** each phase adds domain + integration tests and updates `AGENTS.md` (Status, Roadmap, API surface).

---

## Phase 0 — Architecture & tooling foundation

- Back up `src\Oki.Api\oki.db`.
- Create projects `Oki.Domain`, `Oki.Application`, `Oki.Infrastructure`; add to `Oki.slnx`; move code:
  Entities + `PortfolioCalculator` → Domain; DbContext, DbInitializer, migrations, Yahoo provider → Infrastructure
  (set `MigrationsAssembly`; migration IDs unchanged so existing DB history stays valid); endpoint logic → Application services.
- Add `Oki.Domain.Tests`; keep all existing tests green; update dotnet-ef commands in AGENTS.md/README.
- API hygiene: global ProblemDetails/exception handler, Serilog (console + rolling file), `IClock`, `ICurrentUser`.
- Web: add Tailwind v4 (`@tailwindcss/vite`), keep dark theme tokens, new layout with sidebar nav; add Vitest + Testing Library.

## Phase 1 — Foundation & security

- Roles (`User`, `Admin`) – role-ready; restrict shared instrument-catalog edits to Admin (or creator), first user = Admin.
- `IEncryptor` (AES-256-GCM) + `[Encrypted]` value converter; key from env; startup fails outside Development without key.
- `AuditLog` entity + SaveChanges interceptor (who/what/when, entity, action; no sensitive values) + auth events.
- Rate limiting on `/api/auth/*`; password policy; optional refresh tokens / shorter JWT lifetime.
- User profile/settings: base currency (PLN), tax profile (gross salary – encrypted, tax scale: 12/32% vs 19% linear), locale.

## Phase 2 — Portfolio management

- Account types: add `Brokerage`, `Cash`; unique `(UserId, Type)` only for IKE/IKZE/OKI (filtered index); migration.
- Account currency; transaction currency + `FxRate` (to PLN); new tx types: `Interest`, `Tax` (withholding/Belka),
  `TransferIn`/`TransferOut` (between own accounts), `Split`.
- Edit transactions (PUT) with oversell re-validation; pagination + filters on transaction list.
- `Instrument.ProviderSymbol` (default derived: GPW → `.WA`, US → none, override for UCITS e.g. `VWCE.DE`).
- Valuation: quotes for held instruments → market value, unrealized P/L, total return, allocation (by account, asset class,
  currency, region), XIRR/TWR per account and total.
- Web: Dashboard page (totals, allocation donut, per-account cards, top movers), improved account detail, tx edit form.

## Phase 2 decisions

- `FxRate` is stored on each transaction and `Currency` on each account/transaction, but **not yet applied** to cash/P&L math —
  all amounts remain face value (consistent with the existing "no FX" limitation). Real NBP-based conversion to PLN is Phase 3
  work; valuation/dashboard totals become `null` instead of silently mixing currencies when any held position lacks a quote.
- XIRR is implemented now (money-weighted return from external flows — Deposit/TransferIn/Withdrawal/TransferOut — to today's
  cash + market value). True time-weighted return (TWR) needs persisted daily snapshots and is deferred to Phase 3.
- `Brokerage`/`Cash` accounts allow multiple per user; `IKE`/`IKZE`/`OKI` stay capped at one via a filtered unique index
  (`AccountTypes.IsCappedToOne`), replacing the old plain `(UserId, Type)` unique index.
- `Instrument.ProviderSymbol` defaults via `InstrumentService.DefaultProviderSymbol`: GPW → `{symbol}.WA`, everything else
  (US, Other) → the symbol unchanged. UCITS ETFs on Xetra/Amsterdam (`Market.Other`) need an explicit override (e.g. `VWCE.DE`).
- `GET /api/accounts/{id}/transactions` now returns a paged envelope (`{ items, total, page, pageSize }`) instead of a plain
  array — a deliberate breaking change, updated in both API tests and the web client.

## Phase 3 — Market data (PRD Phase 4, moved earlier)

- Persist `PriceBar` (instrumentId, date, close, adjClose, currency, source) and `FxRate` (NBP table A, date, currency, mid).
- `IFxProvider` → NBP API client (`api.nbp.pl`); `IQuoteProvider` → Yahoo primary, Stooq fallback; outage tolerance.
- Background job (`BackgroundService` + `PeriodicTimer`, or Quartz if needed): daily close + FX ingestion, backfill on new instrument.
- Daily `PortfolioSnapshot` per account (value, cost, cash, PLN) → portfolio value history chart.
- Market endpoints read from persisted data first; public endpoint stays restricted to known symbols.

## Phase 3 decisions

- Persisted market data is stored in `PriceBar` (unique by instrument/date), `FxRate` (unique by currency/date), and
  `PortfolioSnapshot` (unique by account/date). An EF migration is mandatory for these tables.
- Quotes: Yahoo primary, Stooq fallback (only `.WA`/`.DE`/`.AS` and bare US tickers are mapped) behind `IQuoteProvider`.
  Market endpoints are live-first; when providers fail they fall back to persisted `PriceBar` rows (history trimmed to the range).
- NBP Table A via `IFxProvider` (latest table within the last 10 days, so weekends/holidays work). Valuations are
  **PLN-based**: market value and cost basis use the latest known rate, external cash flows (XIRR) use the transaction's
  `FxRate`; realized P/L stays in the instrument currency's face value. A position with no known rate gets no market value
  (it is never silently valued at 1). Buy/sell commission is included in cash.
- `MarketDataRefreshWorker` refreshes every 24 h (30 s start delay; `MarketData:RefreshEnabled=false` disables it): 1y of
  bars for new instruments, 1m otherwise, today's NBP rates, and one snapshot per account/day (cash + market value, or cost basis if unpriced).
- `POST /api/market/refresh` refreshes only the caller's instruments/accounts. `GET /api/accounts/{id}/snapshots?days=` returns the
  owned account's persisted history for charting.- True time-weighted return (TWR) remains deferred until a sufficiently complete snapshot/backfill history exists.

## Phase 4 — XTB import (PRD Phase 3)

- Parser for XTB exports (cash operations + closed/open positions; CSV per PRD, xlsx support as follow-up since XTB often exports xlsx).
- Flow: upload → parse → **preview** (rows with status: new / duplicate / error / unmapped instrument) → user maps unknown
  symbols → commit. Max file size, strict validation.
- `ImportBatch` + `ImportRow` entities; duplicate detection by XTB operation ID, fallback hash of (account, date, type, symbol, qty, amount).
- Undo/rollback a whole batch; imported tx flagged with source + batchId.
- Web: Import wizard page. Sample anonymized XTB files as test fixtures.

## Phase 5 — GEM strategy engine

- Config per user: equity-US / equity-exUS / bonds (+ T-bill/cash proxy) instruments (UCITS available in PL, e.g. CSPX/SXR8, EXUS/IWDA-ex, IBTA/EUNH – user-selected), lookback (12m default, optional 12-1), rebalance day.
- Domain: relative momentum (US vs exUS), absolute momentum (winner vs T-bill/cash), signal = asset to hold.
- Monthly `GemSignal` history persisted with inputs (auditability); rebalance suggestion vs current OKI/IKE holdings.
- Backtest from persisted monthly closes: equity curve, CAGR, max drawdown, volatility, Sharpe, vs buy-and-hold; costs/slippage param.
- Web: GEM page (current signal, momentum table, history, backtest chart) + disclaimer.

## Phase 6 — Notifications (Discord)

- `INotifier` + Discord webhook implementation (webhook URL encrypted per user), test-send button, retry/backoff.
- Events: GEM signal change, portfolio milestones (value thresholds, ATH), contribution-limit warnings (80/100%), monthly report
  (value, contributions, return, allocation, GEM status).
- `NotificationRule` + `NotificationLog` (dedupe, audit). Scheduler via the Phase 3 background infrastructure.
- Signal messenger / email: interface ready, implementation in future roadmap.

## Phase 7 — Retirement modules (IKZE / IKE / OKI) + treasury bonds

- `TaxYearConfig` (per year: IKE limit, IKZE limit + self-employed limit, OKI limit/rules, PIT brackets, Belka 19%, IKZE exit tax 10%).
- Contribution tracking per account per year (deposits − allowed corrections), progress bars, warnings on over-limit deposit.
- **IKZE planner:** gross salary + tax scale → yearly tax refund, reinvested-refund projection, net at 65 after 10% flat tax;
  compare vs brokerage (19% Belka on gains).
- **IKE planner:** limits, contribution history, long-term projection (no Belka if held to 60/55 rules), vs brokerage.
- **OKI planner:** contributions, limits, configurable tax assumptions, retirement simulation (rules flagged as unverified until 2027).
- Shared projection engine: deterministic (expected return, inflation, contribution growth) + optional Monte Carlo percentile bands.
- Polish treasury bonds (from AGENTS roadmap): series (EDO, COI, ROR, DOR, TOS, OTS…), first-year rate, margin + CPI indexation,
  capitalization/coupons, early-redemption fee, current value, maturity calendar; usable inside IKE/IKZE.
- Web: Retirement hub with three planners + limits overview.

## Phase 8 — Net worth & goals

- Manual `Asset` (real estate, car, cash outside brokers, PPK…) and `Liability` (mortgage, loans) – balances encrypted.
- `NetWorthSnapshot` (monthly auto + manual), history chart, breakdown assets vs liabilities vs investments.
- Goals: FIRE (expenses × 1/SWR), emergency fund (N months of expenses), retirement, house purchase, custom;
  target, deadline, linked accounts/assets, progress, required monthly contribution, projected completion date.
- Web: Net worth page, Goals page; milestones feed into Discord notifications.

## Phase 9 — Retirement & tax optimization

- Optimizer: given monthly savings budget, salary/tax scale, horizon, expected returns and remaining yearly limits → compare
  scenarios (IKZE / IKE / OKI / brokerage / bonds) after tax at horizon; recommend allocation (fill wrappers in order of
  marginal after-tax benefit, respecting limits, liquidity needs and goals).
- Sensitivity table (return, horizon, tax scale at withdrawal); persisted `CalculationRun` for every recommendation.
- Brokerage tax helper: realized gains/dividends per year for PIT-38 support (estimate, not tax advice).
- Web: Tax optimizer page with scenario comparison chart + disclaimer.

## Phase 10 — AI assistant (outline only)

- `IAiProvider` abstraction (cloud provider or local Ollama), explicit user opt-in, data minimization (aggregates, no
  identifiers), prompt + context logging for audit, read-only (AI never mutates data).
- Features: Financial Assistant (Q&A over own data), Portfolio Review, Tax Advisor (on top of Phase 9 engine), Wealth Coach.
- Detailed design deferred until Phases 0–9 are done.

## Phase 11 — Deployment (only when explicitly asked)

- Multi-stage Dockerfile (API serves `web/dist`), Caddy HTTPS, env-based secrets (`Jwt__Key`, `Encryption__Key`),
  PostgreSQL provider + migration path (or SQLite on volume), nightly backups, GitHub Actions CI, locked-down CORS.
- Security carry-overs from Phase 1:
  - Secrets: keep `Jwt__Key` and `Encryption__Key` in a secrets manager (or at least host env/secret files), never in the repo; back the encryption key up separately (losing it makes encrypted data unreadable).
  - Fail startup outside Development when `Jwt:Key` is missing or still the dev default (already enforced for `Encryption:Key`).
  - Encryption key rotation: support several key versions (`v1:`, `v2:`, ...), decrypt with the matching key, re-encrypt on write plus a re-encryption job.
  - Dependency and vulnerability scanning in CI (`dotnet list package --vulnerable`, `npm audit`, Dependabot).
  - Rate limiting behind the reverse proxy: configure forwarded headers so limits use the real client IP.
  - Revisit JWT in `localStorage` (httpOnly cookie or refresh tokens + short access tokens) and role changes only applying after token expiry.

## Future roadmap (from PRD)

Backtest enhancements, advanced tax optimization, AI assistant, Signal notifications, email reports, i18n PL/EN, PWA.

## Notes / risks

- Yahoo endpoint is unofficial → persistence + Stooq fallback mitigate outages.
- Tax/limit values change yearly and OKI rules are not final → always configurable, show "verify" warnings.
- Restructure (Phase 0) touches everything → do it first, in small steps, with tests green after each move.
- Encrypted columns cannot be queried in SQL → aggregate in memory (fine for personal data volumes).
- SQLite decimal handling (stored as TEXT) → avoid SQL-side decimal ordering/aggregation; matters less on PostgreSQL.
