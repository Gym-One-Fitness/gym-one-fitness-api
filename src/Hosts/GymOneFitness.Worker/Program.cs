using GymOneFitness.Facilities;
using GymOneFitness.Infrastructure;
using GymOneFitness.Presentation;
using Microsoft.AspNetCore.Builder;

namespace GymOneFitness.Worker;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Logging.AddRedactedStructuredLogging();
        builder.Services.AddFacilities();
        builder.Services.AddHostHealth("Worker");
        builder.Services.AddApiProblemDetails();
        builder.Services.AddFoundationAuditTrail();

        var app = builder.Build();
        app.UseApiProblemDetails();
        app.MapHostHealth();
        app.Run();
    }
}
