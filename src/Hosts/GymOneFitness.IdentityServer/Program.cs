using GymOneFitness.Infrastructure;

namespace GymOneFitness.IdentityServer;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddHostHealth("Identity");

        var app = builder.Build();
        app.MapHostHealth();
        app.Run();
    }
}
