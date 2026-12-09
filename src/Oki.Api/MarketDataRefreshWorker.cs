using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Oki.Application;

namespace Oki.Api;

public class MarketDataRefreshWorker(IServiceScopeFactory scopeFactory, ILogger<MarketDataRefreshWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<MarketDataService>();
                var result = await service.RefreshAsync(stoppingToken);
                log.LogInformation("Market refresh: {PriceBars} price bars, {FxRates} FX rates, {Snapshots} snapshots", result.PriceBars, result.FxRates, result.Snapshots);
            }
            catch (Exception e)
            {
                log.LogWarning(e, "Scheduled market refresh failed");
            }
            await Task.Delay(TimeSpan.FromHours(24), stoppingToken);
        }
    }
}
