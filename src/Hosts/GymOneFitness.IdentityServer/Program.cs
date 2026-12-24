using GymOneFitness.Infrastructure;

namespace GymOneFitness.IdentityServer;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Logging.AddRedactedStructuredLogging();
        builder.Services.AddHostHealth("Identity");
        builder.Services.AddFoundationAuditTrail();

        var app = builder.Build();
        app.UseRequestTracing();
        app.MapHostHealth();
        app.Run();
    }
}
