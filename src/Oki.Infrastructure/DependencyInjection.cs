using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Oki.Application;
using Oki.Infrastructure.Persistence;
using Oki.Infrastructure.Security;

namespace Oki.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string? connectionString, string? encryptionKey)
    {
        services.AddSingleton<IEncryptor>(new AesGcmEncryptor(encryptionKey));
        services.AddScoped<AuditInterceptor>();
        services.AddDbContext<AppDbContext>((sp, o) => o
            .UseSqlite(connectionString, b => b.MigrationsAssembly(typeof(AppDbContext).Assembly.GetName().Name))
            .AddInterceptors(sp.GetRequiredService<AuditInterceptor>()));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IAuditLog, AuditLogService>();
        services.AddSingleton<IClock, SystemClock>();
        return services;
    }
}
