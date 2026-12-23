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
| 5     | GEM strategy engine                                | 3          | done   |
| 6     | Discord notifications                              | 5          | todo   |
| 7     | Retirement modules (IKZE/IKE/OKI) + bonds          | 1, 2       | done   |
| 8     | Net worth & goals                                  | 3          | todo   |
| 9     | Public IKE vs IKZE decision tool + OKI info page   | 7          | done        |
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
  Oki.Domain.Tests/    Fast unit tests of pure calculators (portfolio, GEM, retirement projections, bonds, IKE vs IKZE).
  Oki.Api.Tests/       Integration tests (WebApplicationFactory, temp SQLite, fakes for all network ports).
web/                   React 19 + TS + Vite + TanStack Query + Recharts + Tailwind v4 (+ Vitest)
```

Rules carried over from AGENTS.md: migrations mandatory, positions derived (never stored), no network in tests, never delete
`oki.db` (back it up before the restructure), comment only non-obvious code, disclaimers on strategy/tax features.

## Cross-cutting concerns (apply in every phase)

- **Auditability:** every calculation that produces a recommendation/projection stores its inputs + version + result
  (`CalculationRun` table: type, userId, inputJson, outputJson, engineVersion, createdAt). Prices/FX/snapshots are persisted so
  results are reproducible. The public Phase 9 comparison is an exception: it does not persist runs or log inputs.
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
- Backtest from completed monthly closes: equity curve, CAGR, max drawdown, volatility, Sharpe, vs a 50/50 benchmark; costs/slippage param.
- Web: GEM page (current signal, momentum table, history, backtest chart) + disclaimer. Configuration shows selected
  instruments and uses the shared search dialog with scrollable results and type filters.

## Phase 5 decisions

- `GemConfig` is one row per user (unique `UserId` index); `GemSignal` is persisted per user per month (unique `UserId,Date`),
  storing the trailing returns used and the resulting signal directly (not routed through the generic `CalculationRun`
  table) so the history view has a single source of truth; backtests still log a `CalculationRun` (`Type=GemBacktest`).
- `/gem` is public. Search for three instruments and calculate the signal or backtest without signing in or modifying
  the catalog. Both fetch up to five years of price history from the quote providers on demand and don't save public runs.
  `/gem/account` is optional and retains saved settings and the holdings comparison; it fetches history with saved
  `PriceBar` data as a fallback. Notifications are still Phase 6 and require sign-in.
- Momentum uses the last available close in each completed calendar month of a consecutive shared period. The public
  signal requires data through the most recently completed month and reports tickers with missing coverage. Returns
  are in each instrument's native currency and aren't guaranteed to include dividends. Relative momentum ties prefer
  US equities; the equity winner must strictly beat the bond proxy. The backtest starts after the lookback warm-up.
- Rebalance suggestion compares the signal's instrument against the user's net positions (across all own accounts) in
  the three configured instruments, derived via `PortfolioCalculator`; it's advisory text, not an automated trade.
- The backtest benchmark is a monthly-rebalanced 50/50 US/ex-US equities blend (not a fixed-share buy-and-hold); a
  round-trip cost (`costBps`) is charged only on the month a holding changes. Sharpe uses the window's average bonds
  return, annualized, as the risk-free rate.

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

## Phase 9 — Public IKE vs IKZE decision tool + OKI info page

Replace Phase 9a's seven-strategy engine, API, UI and tests. The new comparison answers: given my income and monthly investment
budget, which account should take my own deposits first, and would splitting them improve the outcome? OKI is informational only in Phase 9. Drop the
general multi-wrapper optimizer and per-recommendation `CalculationRun`.

### Tax assumptions

- **Employment:** derive annual PIT-taxable income from monthly gross. Deduct employee social ZUS (pension/disability 11.26%
  up to the annual 30× cap, sickness 2.45% uncapped) and standard annual employment costs (KUP, PLN 3,000). The health
  contribution is not deductible. Apply under-26 relief to eligible employment revenue up to the configured limit
  (PLN 85,528), by age in each simulated year; the toggle defaults on under 26.
- **Self-employment:** enter annual taxable income (*dochód*) directly; use the self-employed IKZE contribution limit.
  On the PIT scale, the refund is the difference in PIT before and after the IKZE deduction, accounting for brackets and
  the allowance. Linear relief uses the configured linear rate on the deductible contribution.
- Store the employment settings in `TaxYearConfig` with defaults, an EF migration, seeds and admin PUT support. The seeded
  2026 ZUS cap is PLN 282,600 (verify). The 2027 seed carries forward 2026 employment assumptions and IKE/IKZE values;
  its OKI asset exemption and annual levy are provisional. Surface the assumptions and verify them yearly.
- **Withdrawals:** model IKE qualification at age 60 with five contribution years (no Belka), and IKZE at age 65 with
  five contribution years (configured 10% exit tax). Early IKE exits pay Belka on gains, as does taxable brokerage.
  Early IKZE exits are taxed separately on the PIT scale, not added to modeled income.

### Comparison and public routes

- `IkeIkzeComparison` uses the current year's config (not a 2027 minimum), with a deterministic nominal PLN simulation:
  frozen income and rules, zero opening balances and start-of-year deposits. No inflation, salary growth, Monte Carlo
  or partial withdrawal modeling. Extract shared PIT math into `PolishIncomeTax` without changing Phase 7 results.
- Compare **IKE only**, **IKZE only** and **both** against the same-budget taxable brokerage baseline. For both, test
  IKZE-first and IKE-first and keep the better retirement outcome. Route budget above wrapper limits to brokerage.
  Show four IKZE refund treatments: reinvest in brokerage, deposit in IKE or IKZE, or spend it (excluded from modeled
  wealth). After the following year's budget allocation, reinvested refunds use the remaining annual wrapper room,
  with excess going to brokerage. IKZE deposits funded by refunds are separate from the budget and count toward
  that year's deduction. A plan with no IKZE deposits earns no refund. The last retained refund is cash due, not
  a funded contribution. Early withdrawal is modeled at the start of the following tax year before new deposits.
- **`/compare` (IKE vs IKZE):** collect employment type, monthly gross or annual taxable income, monthly budget, current
  and retirement ages, expected return and young-relief choice. When signed in, prefill from profile where applicable
  (annual gross ÷ 12 for employee salary; Linear maps to self-employed linear).
  Lead with IKE or IKZE for the user's own deposits in the active refund mode. Show the after-tax difference vs the other
  account and brokerage, including ties or a brokerage lead, the annual account limit and any overflow to brokerage.
  Explain PIT savings and exit taxes. Label an IKE used only for IKZE refunds explicitly; it still requires a second wrapper.
  Offer a collapsed optional split only if a distinct scenario funds both wrappers from the user's own budget and beats both
  standalone outcomes and brokerage by at least PLN 0.01, even if the primary account is below its cap. Show monthly and annual
  deposits, the projected improvement and how limits or tax treatment contribute. A cap alone is not a reason to recommend both.
  When the headline does not fund IKZE or does not beat brokerage, show the first applicable overall-model income band,
  with tested bands in expandable details. The unchanged API ranking and bands cover combined strategies and brokerage.
  They are not thresholds for the headline or the optional panel; the head-to-head chart has its own break-even.
  In the summary and charts, omit a combined scenario that matches a single-wrapper budget split and refund cash flows;
  preserve ties between distinct strategies. The chart leader marks the highest projected value across scenarios, not
  the headline choice. Keep labeled scenarios in the detailed tables of contributions, refunds,
  withdrawal taxes, after-tax balances and XIRR, with signed brokerage differences and a clear neutral state.
  Show the IKZE-minus-IKE income sensitivity in PLN and %, with bracket markers and break-even income
  (null with a reason if IKZE always or never wins in range). Include refund-dependent cap and tax boundaries in the
  break-even and recommendation sweeps. Show 5/10/15-year withdrawal estimates without changing the retirement
  allocation. A selectable explorer uses the existing year series for IKE, IKZE, taxable brokerage and a distinct
  combined plan in the active refund mode. Show after-tax value, own deposits and signed gain/loss vs those deposits
  at 5/10/15 years and retirement: merge a matching retirement horizon and mark later horizons unavailable.
  Retained refunds (including cash still due) count in the gain; spent refunds do not count in net withdrawal value
  or gain. The top summary previews the nearest strictly earlier horizons for the headline strategy in the selected mode
  against brokerage, or says none are available. Include return sensitivity at 4/7/10% plus the user's rate,
  assumptions, a short IKE/IKZE guide and print export.
- **`/oki` (OKI):** explain OKI and how it differs from IKE/IKZE. Show the provisional asset-tax threshold and annual
  rate from tax-year config, not as a deposit quota, with a verify note. Keep the existing Phase 7 OKI planner in
  authenticated `/retirement` unchanged. The Phase 7 IKZE planner also retains its gross-as-taxable assumption.
- Both public pages are in the nav for everyone and state that they are not financial advice.
- **API:** anonymous `POST /api/public/ike-ikze-compare` returns `400 ValidationProblem` for invalid input or missing
  current-year config; it does not persist runs or log inputs. Anonymous `GET /api/public/tax-years/{year}` serves
  public assumptions for OKI and form hints (`404` for a missing year). Both use the existing per-IP public rate limit
  (`RateLimiting:PublicPermitPerMinute`, default 30). Remove `POST /api/public/retirement-compare`.
- **Tests:** Domain coverage for taxable income (cap, KUP and young relief), refunds at PIT boundaries and on linear tax,
  refund modes, fill order, overflow, early exit and break-even; keep Phase 7 tests green. API coverage for anonymous
  access, validation, missing years and removal of the old endpoint. Vitest coverage for form validation, mocked results,
  profile prefill, below-limit IKE/IKZE winners, optional splits with and without cap overflow, grosz-level gains,
  brokerage leads/ties, distinct refund cash flows, exact explorer balances and
  gains across modes, short horizons and spent refunds, and config-driven OKI content.

## Phase 10 — AI assistant (outline only)

- `IAiProvider` abstraction (cloud provider or local Ollama), explicit user opt-in, data minimization (aggregates, no
  identifiers), prompt + context logging for audit, read-only (AI never mutates data).
- Features: Financial Assistant (Q&A over own data), Portfolio Review, Tax Advisor, Wealth Coach.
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

Backtest enhancements, AI assistant, Signal notifications, email reports, i18n PL/EN, PWA.

- **PIT-38 brokerage tax helper (separate later task):** estimate annual realized gains and dividends for PIT-38 support;
  not tax advice and not part of Phase 9.

## Notes / risks

- Yahoo endpoint is unofficial → persistence + Stooq fallback mitigate outages.
- Tax/limit values change yearly and OKI rules are not final → always configurable, show "verify" warnings.
- Restructure (Phase 0) touches everything → do it first, in small steps, with tests green after each move.
- Encrypted columns cannot be queried in SQL → aggregate in memory (fine for personal data volumes).
- SQLite decimal handling (stored as TEXT) → avoid SQL-side decimal ordering/aggregation; matters less on PostgreSQL.
