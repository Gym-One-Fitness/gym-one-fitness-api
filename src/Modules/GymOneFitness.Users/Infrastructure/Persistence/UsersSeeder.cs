using GymOneFitness.Users.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GymOneFitness.Users.Infrastructure.Persistence;

internal sealed class UsersSeeder(UsersDbContext dbContext) : IUsersSeeder
{
    internal static readonly DateTimeOffset SeedTimestamp = new(2026, 12, 24, 0, 0, 0, TimeSpan.Zero);

    public async Task SeedFictionalUserAsync(string issuer, CancellationToken cancellationToken = default)
    {
        var validatedIssuer = ValidateIssuer(issuer);
        await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO users.users (id, issuer, subject, status, created_at, updated_at, version)
            VALUES (
                {FictionalUserSeed.AccountId},
                {validatedIssuer},
                {FictionalUserSeed.Subject},
                {UserStatus.Active},
                {SeedTimestamp},
                {SeedTimestamp},
                1)
            ON CONFLICT (issuer, subject) DO NOTHING
            """, cancellationToken);
    }

    internal static string ValidateIssuer(string issuer)
    {
        if (string.IsNullOrWhiteSpace(issuer)
            || issuer.Any(character => char.IsWhiteSpace(character) || char.IsControl(character))
            || !Uri.TryCreate(issuer, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new ArgumentException(
                "The configured issuer must be an absolute HTTP or HTTPS URI without whitespace, control characters, user info, query or fragment.",
                nameof(issuer));
        }

        return issuer;
    }
}
