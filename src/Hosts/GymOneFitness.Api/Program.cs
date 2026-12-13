using GymOneFitness.Facilities;
using GymOneFitness.Infrastructure;

namespace GymOneFitness.Api;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddFacilities();
        builder.Services.AddHostHealth("Business");

        var app = builder.Build();
        app.MapHostHealth();
        app.Run();
    }
}
