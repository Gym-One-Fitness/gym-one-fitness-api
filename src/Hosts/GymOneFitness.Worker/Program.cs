using GymOneFitness.Facilities;
using GymOneFitness.Infrastructure;
using Microsoft.AspNetCore.Builder;

namespace GymOneFitness.Worker;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddFacilities();
        builder.Services.AddHostHealth("Worker");

        var app = builder.Build();
        app.MapHostHealth();
        app.Run();
    }
}
