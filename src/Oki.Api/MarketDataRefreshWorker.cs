using Oki.Application;

namespace Oki.Api;

// Daily refresh of price bars, NBP rates and account snapshots. Disable with MarketData:RefreshEnabled=false (tests do).
public class MarketDataRefreshWorker(IServiceScopeFactory scopeFactory, IConfiguration config, ILogger<MarketDataRefreshWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("MarketData:RefreshEnabled", true)) return;

        // Let the app finish starting (migrations, first requests) before hitting external providers.
        await Task.Delay(TimeSpan.FromSeconds(config.GetValue("MarketData:InitialDelaySeconds", 30)), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var result = await scope.ServiceProvider.GetRequiredService<MarketDataService>().RefreshAllAsync(stoppingToken);
                log.LogInformation("Market refresh: {PriceBars} price bars, {FxRates} FX rates, {Snapshots} new snapshots",
                    result.PriceBars, result.FxRates, result.Snapshots);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogWarning(e, "Scheduled market refresh failed");
            }
            await Task.Delay(TimeSpan.FromHours(24), stoppingToken);
        }
    }
}
