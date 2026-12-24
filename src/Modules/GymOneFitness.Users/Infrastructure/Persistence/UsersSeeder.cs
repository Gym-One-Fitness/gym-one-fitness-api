using GymOneFitness.Users.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GymOneFitness.Users.Infrastructure.Persistence;

internal sealed class UsersSeeder(UsersDbContext dbContext) : IUsersSeeder
{
    internal static readonly DateTimeOffset SeedTimestamp = new(2026, 12, 24, 0, 0, 0, TimeSpan.Zero);

    public async Task SeedFictionalUserAsync(CancellationToken cancellationToken = default)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO users.users (id, issuer, subject, status, created_at, updated_at, version)
            VALUES (
                {FictionalUserSeed.AccountId},
                {FictionalUserSeed.Issuer},
                {FictionalUserSeed.Subject},
                {UserStatus.Active},
                {SeedTimestamp},
                {SeedTimestamp},
                1)
            ON CONFLICT (issuer, subject) DO NOTHING
            """, cancellationToken);
    }
}
