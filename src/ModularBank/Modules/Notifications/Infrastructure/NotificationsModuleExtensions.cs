using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModularBank.Modules.Notifications.Application;
using ModularBank.Shared.Infrastructure.Observability;
using Npgsql;

namespace ModularBank.Modules.Notifications.Infrastructure;

public static class NotificationsModuleExtensions
{
    public static IServiceCollection AddNotificationsModule(
        this IServiceCollection services,
        string connectionString,
        IConfiguration configuration)
    {
        var dataSource = new NpgsqlDataSourceBuilder(connectionString)
            .EnableDynamicJson()
            .Build();
        services.AddDbContext<NotificationsDbContext>(opt =>
            opt.UseNpgsql(dataSource));

        var mode = configuration["Notifications:Mode"] ?? "Local";
        if (string.Equals(mode, "Remote", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHttpClient<INotificationsService, HttpNotificationsService>(client =>
            {
                var baseUrl = configuration["Notifications:RemoteBaseUrl"]
                    ?? throw new InvalidOperationException("Notifications:RemoteBaseUrl is required when Notifications:Mode=Remote.");
                client.BaseAddress = new Uri(baseUrl);
            })
            .AddHttpMessageHandler<CorrelationIdHttpMessageHandler>();
        }
        else
        {
            services.AddScoped<INotificationsService, NotificationsService>();
        }

        return services;
    }
}
