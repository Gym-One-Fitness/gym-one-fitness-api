using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GymOneFitness.Infrastructure;

public static class HostHealth
{
    public static void AddHostHealth(this IServiceCollection services, string database)
    {
        services.AddOptions<DatabaseOptions>()
            .Configure<IConfiguration>((options, config) =>
                options.ConnectionString = config.GetConnectionString(database))
            .Validate(options => options.IsValid(),
                $"ConnectionStrings:{database} must specify a PostgreSQL host and database.")
            .ValidateOnStart();

        services.AddHealthChecks()
            .AddCheck<PostgresReadiness>("postgres", timeout: TimeSpan.FromSeconds(3));
    }

    public static void MapHostHealth(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        endpoints.MapHealthChecks("/health/ready");
    }
}
