using GymOneFitness.Facilities;
using GymOneFitness.Infrastructure;
using GymOneFitness.Presentation;
using GymOneFitness.Users;

namespace GymOneFitness.Api;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Logging.AddRedactedStructuredLogging();
        builder.Services.AddFacilities();
        builder.Services.AddUsers(builder.Configuration.GetConnectionString("Business"));
        builder.Services.AddHostHealth("Business");
        builder.Services.AddApiProblemDetails();
        builder.Services.AddFoundationAuditTrail();

        var app = builder.Build();
        app.UseApiProblemDetails();
        app.MapHostHealth();
        app.Run();
    }
}
