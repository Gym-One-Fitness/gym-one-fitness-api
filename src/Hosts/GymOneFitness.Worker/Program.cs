using GymOneFitness.Facilities;
using GymOneFitness.Infrastructure;
using GymOneFitness.Presentation;
using GymOneFitness.Users;
using GymOneFitness.Worker.Outbox;
using Microsoft.AspNetCore.Builder;

namespace GymOneFitness.Worker;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Logging.AddRedactedStructuredLogging();
        builder.Services.AddFacilities();
        builder.Services.AddUsers(builder.Configuration.GetConnectionString("Worker"));
        builder.Services.AddHostHealth("Worker");
        builder.Services.AddOptions<OutboxOptions>()
            .BindConfiguration("Outbox")
            .Validate(options => options.IsValid(), "Outbox limits or intervals are invalid.")
            .ValidateOnStart();
        builder.Services.AddSingleton<OutboxMetrics>();
        builder.Services.AddHostedService<OutboxPoller>();
        builder.Services.AddApiProblemDetails();
        builder.Services.AddFoundationAuditTrail();

        var app = builder.Build();
        app.UseApiProblemDetails();
        app.MapHostHealth();
        app.Run();
    }
}
