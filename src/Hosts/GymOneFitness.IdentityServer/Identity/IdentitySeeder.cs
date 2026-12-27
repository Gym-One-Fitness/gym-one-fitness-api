using GymOneFitness.IdentityServer.Configuration;
using GymOneFitness.IdentityServer.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GymOneFitness.IdentityServer.Identity;

internal interface IIdentitySeeder
{
    Task SeedAsync(CancellationToken cancellationToken = default);
}

internal sealed class IdentitySeeder(
    IdentityDatabaseContext dbContext,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IHostEnvironment environment,
    IOptions<IdentitySeedOptions> options,
    Func<CancellationToken, Task>? afterUserCreated = null) : IIdentitySeeder
{
    internal const string Subject = "fictional-foundation-user";
    internal const string CustomerRole = "Customer";
    internal const string FictionalEmail = "fictional-foundation-user@gymonefitness.example";

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var seed = options.Value;
        if (!seed.Enabled)
        {
            return;
        }

        if (environment.IsProduction())
        {
            throw new InvalidOperationException("Seeding is disabled in Production.");
        }

        if (string.IsNullOrWhiteSpace(seed.Password) || seed.Password.Length < 15)
        {
            throw new InvalidOperationException(
                "Seed:Password must be at least 15 characters when seeding is enabled.");
        }

        if (await userManager.FindByIdAsync(Subject) is not null)
        {
            return;
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            if (!await roleManager.RoleExistsAsync(CustomerRole))
            {
                var roleResult = await roleManager.CreateAsync(new IdentityRole(CustomerRole));
                EnsureSucceeded(roleResult, "The fictional Customer role could not be created.");
            }

            var user = new ApplicationUser
            {
                Id = Subject,
                UserName = Subject,
                Email = FictionalEmail,
                EmailConfirmed = true
            };
            var createResult = await userManager.CreateAsync(user, seed.Password);
            EnsureSucceeded(createResult, "The fictional account could not be created.");

            if (afterUserCreated is not null)
            {
                await afterUserCreated(cancellationToken);
            }

            var roleAddResult = await userManager.AddToRoleAsync(user, CustomerRole);
            EnsureSucceeded(roleAddResult, "The fictional Customer role could not be assigned.");
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    private static void EnsureSucceeded(IdentityResult result, string message)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(message);
        }
    }
}

internal sealed class IdentitySeedHostedService(
    IServiceScopeFactory scopeFactory, IOptions<IdentitySeedOptions> options) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IIdentitySeeder>().SeedAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
