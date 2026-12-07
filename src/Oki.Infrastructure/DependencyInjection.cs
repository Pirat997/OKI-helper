using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Oki.Application;
using Oki.Infrastructure.Persistence;

namespace Oki.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(connectionString,
            b => b.MigrationsAssembly(typeof(AppDbContext).Assembly.GetName().Name)));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddSingleton<IClock, SystemClock>();
        return services;
    }
}
