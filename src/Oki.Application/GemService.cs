using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Oki.Application.Quotes;
using Oki.Domain;
using Oki.Domain.Portfolio;

namespace Oki.Application;

public record GemConfigRequest(int EquityUsInstrumentId, int EquityExUsInstrumentId, int BondsInstrumentId,
    int LookbackMonths, bool SkipMostRecentMonth, int RebalanceDay);

public record GemConfigDto(int EquityUsInstrumentId, string EquityUsSymbol, int EquityExUsInstrumentId, string EquityExUsSymbol,
    int BondsInstrumentId, string BondsSymbol, int LookbackMonths, bool SkipMostRecentMonth, int RebalanceDay);

public record GemHolding(int InstrumentId, string Symbol, decimal Quantity);

public record GemSignalDto(DateOnly Date, decimal EquityUsReturn, decimal EquityExUsReturn, decimal BondsReturn,
    GemAsset Signal, string EngineVersion);

public record GemRebalanceSuggestion(GemAsset Signal, int SignalInstrumentId, string SignalSymbol,
    IReadOnlyList<GemHolding> CurrentHoldings, bool AlreadyAligned, string Note);

public record GemStatusDto(GemConfigDto Config, GemSignalDto? CurrentSignal, GemRebalanceSuggestion? Rebalance);

public record GemBacktestRequest(int? Months, decimal CostBps);

// GEM (Global Equities Momentum): monthly relative momentum (US vs ex-US equities) + absolute momentum (winner vs
// bonds/T-bill proxy). Saved strategies persist monthly signals and backtest runs. Not financial advice.
public class GemService(IAppDbContext db, ICurrentUser user, IClock clock, GemMarketHistory market)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private Task<GemConfig?> OwnConfigAsync(CancellationToken ct) =>
        db.GemConfigs.FirstOrDefaultAsync(c => c.UserId == user.UserId, ct);

    public async Task<Result<GemConfigDto>> GetConfigAsync(CancellationToken ct)
    {
        var config = await OwnConfigAsync(ct);
        return config is null ? Result<GemConfigDto>.NotFound() : Result<GemConfigDto>.Ok(await ToDtoAsync(config, ct));
    }

    private async Task<GemConfigDto> ToDtoAsync(GemConfig c, CancellationToken ct)
    {
        var ids = new[] { c.EquityUsInstrumentId, c.EquityExUsInstrumentId, c.BondsInstrumentId };
        var symbols = await db.Instruments.Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Symbol, ct);
        return new GemConfigDto(c.EquityUsInstrumentId, symbols.GetValueOrDefault(c.EquityUsInstrumentId, "?"),
            c.EquityExUsInstrumentId, symbols.GetValueOrDefault(c.EquityExUsInstrumentId, "?"),
            c.BondsInstrumentId, symbols.GetValueOrDefault(c.BondsInstrumentId, "?"),
            c.LookbackMonths, c.SkipMostRecentMonth, c.RebalanceDay);
    }

    public async Task<Result<GemConfigDto>> SaveConfigAsync(GemConfigRequest request, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        var ids = new[] { request.EquityUsInstrumentId, request.EquityExUsInstrumentId, request.BondsInstrumentId };
        if (ids.Distinct().Count() != 3)
            errors["instruments"] = ["Choose three different instruments for US equities, ex-US equities and bonds/cash."];
        var known = (await db.Instruments.Where(i => ids.Contains(i.Id)).Select(i => i.Id).ToListAsync(ct)).ToHashSet();
        foreach (var (id, field) in new[] { (request.EquityUsInstrumentId, "equityUsInstrumentId"),
                     (request.EquityExUsInstrumentId, "equityExUsInstrumentId"), (request.BondsInstrumentId, "bondsInstrumentId") })
            if (!known.Contains(id)) errors[field] = ["Unknown instrument."];
        if (request.LookbackMonths is < 1 or > 36) errors["lookbackMonths"] = ["Choose between 1 and 36 months."];
        if (request.RebalanceDay is < 1 or > 28) errors["rebalanceDay"] = ["Choose a day between 1 and 28."];
        if (errors.Count > 0) return Result<GemConfigDto>.Invalid(errors);

        var config = await OwnConfigAsync(ct) ?? new GemConfig { UserId = user.UserId };
        config.EquityUsInstrumentId = request.EquityUsInstrumentId;
        config.EquityExUsInstrumentId = request.EquityExUsInstrumentId;
        config.BondsInstrumentId = request.BondsInstrumentId;
        config.LookbackMonths = request.LookbackMonths;
        config.SkipMostRecentMonth = request.SkipMostRecentMonth;
        config.RebalanceDay = request.RebalanceDay;
        if (config.Id == 0) db.GemConfigs.Add(config);
        await db.SaveChangesAsync(ct);
        return Result<GemConfigDto>.Ok(await ToDtoAsync(config, ct));
    }

    private async Task<List<GemMonthlyCloses>> MonthlyClosesAsync(GemConfig config, CancellationToken ct)
    {
        var ids = new[] { config.EquityUsInstrumentId, config.EquityExUsInstrumentId, config.BondsInstrumentId };
        var catalog = await db.Instruments.AsNoTracking().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        if (catalog.Count != ids.Length) return [];
        var symbols = ids.Select(id => catalog[id].ProviderSymbol
            ?? InstrumentService.DefaultProviderSymbol(catalog[id].Market, catalog[id].Symbol)).ToArray();
        var end = market.LastCompletedMonth;
        var histories = await market.FetchAsync(symbols, ct);
        var live = GemMarketHistory.Align(histories, end);
        if (live.Count >= config.LookbackMonths + (config.SkipMostRecentMonth ? 3 : 2)) return live;

        var bars = await db.PriceBars.AsNoTracking().Where(p => ids.Contains(p.InstrumentId)).ToListAsync(ct);
        var stored = ids.Select(id => GemMarketHistory.Monthly(bars.Where(p => p.InstrumentId == id)
            .Select(p => new PricePoint(p.Date, p.Close)), end)).ToArray();
        var saved = GemMarketHistory.Align(stored);
        for (var i = 0; i < ids.Length; i++)
        {
            foreach (var (month, close) in stored[i]) histories[i].TryAdd(month, close);
        }
        var combined = GemMarketHistory.Align(histories);
        var required = config.LookbackMonths + (config.SkipMostRecentMonth ? 2 : 1);
        return combined.Count < required && saved.Count > combined.Count ? saved : combined;
    }

    // Recomputes and upserts the full monthly signal history (idempotent), so the history view and backtest share one
    // persisted, auditable source of truth.
    private async Task PersistSignalHistoryAsync(List<GemMonthlyCloses> months, GemConfig config, CancellationToken ct)
    {
        var existing = await db.GemSignals.Where(s => s.UserId == user.UserId).ToDictionaryAsync(s => s.Date, ct);

        for (var i = 0; i < months.Count; i++)
        {
            var input = GemCalculator.MomentumAt(months, i, config.LookbackMonths, config.SkipMostRecentMonth);
            if (input is null) continue;

            var signal = GemCalculator.ComputeSignal(input);
            if (existing.TryGetValue(months[i].Date, out var row))
            {
                row.EquityUsReturn = input.EquityUsReturn;
                row.EquityExUsReturn = input.EquityExUsReturn;
                row.BondsReturn = input.BondsReturn;
                row.Signal = signal;
                row.EngineVersion = GemCalculator.Version;
            }
            else
            {
                db.GemSignals.Add(new GemSignal
                {
                    UserId = user.UserId, Date = months[i].Date, EquityUsReturn = input.EquityUsReturn,
                    EquityExUsReturn = input.EquityExUsReturn, BondsReturn = input.BondsReturn, Signal = signal,
                    EngineVersion = GemCalculator.Version,
                });
            }
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task<GemRebalanceSuggestion> RebalanceSuggestionAsync(GemConfig config, GemAsset signal, CancellationToken ct)
    {
        var ids = new[] { config.EquityUsInstrumentId, config.EquityExUsInstrumentId, config.BondsInstrumentId };
        var accountIds = await db.Accounts.Where(a => a.UserId == user.UserId).Select(a => a.Id).ToListAsync(ct);
        var txs = await db.Transactions
            .Where(t => accountIds.Contains(t.AccountId) && t.InstrumentId != null && ids.Contains(t.InstrumentId!.Value))
            .ToListAsync(ct);
        var positions = PortfolioCalculator.Calculate(txs).Positions;

        var symbols = await db.Instruments.Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Symbol, ct);
        var holdings = positions.Select(p => new GemHolding(p.InstrumentId, symbols.GetValueOrDefault(p.InstrumentId, "?"), p.Quantity)).ToList();

        var signalInstrumentId = signal switch
        {
            GemAsset.EquityUs => config.EquityUsInstrumentId,
            GemAsset.EquityExUs => config.EquityExUsInstrumentId,
            _ => config.BondsInstrumentId,
        };
        var aligned = (holdings.Count == 1 && holdings[0].InstrumentId == signalInstrumentId)
            || (holdings.Count == 0 && signal == GemAsset.Bonds);
        var note = aligned
            ? "Your current holdings already match the GEM signal."
            : $"The GEM signal suggests holding {symbols.GetValueOrDefault(signalInstrumentId, "?")}; review your transactions to rebalance.";
        return new GemRebalanceSuggestion(signal, signalInstrumentId, symbols.GetValueOrDefault(signalInstrumentId, "?"), holdings, aligned, note);
    }

    public async Task<Result<GemStatusDto>> StatusAsync(CancellationToken ct)
    {
        var config = await OwnConfigAsync(ct);
        if (config is null) return Result<GemStatusDto>.NotFound();
        var configDto = await ToDtoAsync(config, ct);

        var months = await MonthlyClosesAsync(config, ct);
        GemSignalDto? currentDto = null;
        GemRebalanceSuggestion? rebalance = null;
        if (months.Count >= config.LookbackMonths + (config.SkipMostRecentMonth ? 2 : 1))
        {
            await PersistSignalHistoryAsync(months, config, ct);
            var lastDate = months[^1].Date;
            var signal = await db.GemSignals.AsNoTracking()
                .FirstOrDefaultAsync(s => s.UserId == user.UserId && s.Date == lastDate, ct);
            if (signal is not null)
            {
                currentDto = new GemSignalDto(signal.Date, signal.EquityUsReturn, signal.EquityExUsReturn,
                    signal.BondsReturn, signal.Signal, signal.EngineVersion);
                rebalance = await RebalanceSuggestionAsync(config, signal.Signal, ct);
            }
        }
        return Result<GemStatusDto>.Ok(new GemStatusDto(configDto, currentDto, rebalance));
    }

    public async Task<Result<IReadOnlyList<GemSignalDto>>> HistoryAsync(int take, CancellationToken ct)
    {
        var config = await OwnConfigAsync(ct);
        if (config is null) return Result<IReadOnlyList<GemSignalDto>>.NotFound();
        var signals = await db.GemSignals.AsNoTracking().Where(s => s.UserId == user.UserId)
            .OrderByDescending(s => s.Date).Take(Math.Clamp(take, 1, 600))
            .Select(s => new GemSignalDto(s.Date, s.EquityUsReturn, s.EquityExUsReturn, s.BondsReturn, s.Signal, s.EngineVersion))
            .ToListAsync(ct);
        signals.Reverse();
        return Result<IReadOnlyList<GemSignalDto>>.Ok(signals);
    }

    public async Task<Result<GemBacktestResult>> BacktestAsync(GemBacktestRequest request, CancellationToken ct)
    {
        var config = await OwnConfigAsync(ct);
        if (config is null) return Result<GemBacktestResult>.NotFound();
        if (request.CostBps is < 0 or > 1000)
            return Result<GemBacktestResult>.Invalid(new() { ["costBps"] = ["Enter a cost between 0 and 1,000 basis points."] });
        if (request.Months is < 1 or > 600)
            return Result<GemBacktestResult>.Invalid(new() { ["months"] = ["Choose 1 to 600 months, or leave blank for all available history."] });

        var months = await MonthlyClosesAsync(config, ct);
        var warmup = config.LookbackMonths + (config.SkipMostRecentMonth ? 2 : 1);
        if (request.Months is { } m) months = months.TakeLast(m + warmup).ToList();
        if (months.Count <= warmup)
            return Result<GemBacktestResult>.Invalid(new()
            {
                ["history"] = [$"A backtest needs at least {warmup + 1} consecutive shared monthly closes. Try instruments with longer histories."],
            });

        var result = GemCalculator.Backtest(months, config.LookbackMonths, config.SkipMostRecentMonth, request.CostBps,
            startAfterWarmup: true);
        db.CalculationRuns.Add(new CalculationRun
        {
            Type = "GemBacktest", UserId = user.UserId, CreatedAt = clock.UtcNow, EngineVersion = GemCalculator.BacktestVersion,
            InputJson = JsonSerializer.Serialize(new { config.EquityUsInstrumentId, config.EquityExUsInstrumentId,
                config.BondsInstrumentId, config.LookbackMonths, config.SkipMostRecentMonth, request.CostBps, months }, Json),
            OutputJson = JsonSerializer.Serialize(result, Json),
        });
        await db.SaveChangesAsync(ct);
        return Result<GemBacktestResult>.Ok(result);
    }
}
