using GymOneFitness.Api.Authentication;
using GymOneFitness.Api.Features.GetCurrentAccount;
using GymOneFitness.Api.OpenApi;
using GymOneFitness.Facilities;
using GymOneFitness.Infrastructure;
using GymOneFitness.Infrastructure.Outbox;
using GymOneFitness.Presentation;
using GymOneFitness.Users;
using Microsoft.AspNetCore.OpenApi;

namespace GymOneFitness.Api;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Logging.AddRedactedStructuredLogging();
        builder.Services.AddFacilities();
        builder.Services.AddUsers(builder.Configuration, "Business");
        builder.Services.AddSingleton<OutboxWriter>();
        builder.Services.AddApiAuthentication(builder.Configuration);
        builder.Services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer<AccountOpenApiDocumentTransformer>();
        });
        builder.Services.AddHostHealth("Business");
        builder.Services.AddApiProblemDetails();
        builder.Services.AddFoundationAuditTrail();

        var app = builder.Build();
        app.UseApiProblemDetails();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapHostHealth();
        app.MapGetCurrentAccount();
        app.MapApiOpenApi();
        app.Run();
    }
}
