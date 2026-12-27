using System.Text.Json.Serialization;

namespace GymOneFitness.Users.Contracts;

public sealed record CurrentAccount([property: JsonPropertyName("accountId")] Guid AccountId);

public interface IGetCurrentAccount
{
    Task<Guid?> HandleAsync(string issuer, string subject, CancellationToken cancellationToken = default);
}

public static class FictionalUserSeed
{
    public static readonly Guid AccountId = Guid.Parse("01a27100-0000-7000-8000-000000000001");

    public const string Subject = "fictional-foundation-user";
}

public static class UserStatus
{
    public const string Active = "active";

    public const string Suspended = "suspended";
}

public interface IUsersSeeder
{
    Task SeedFictionalUserAsync(string issuer, CancellationToken cancellationToken = default);
}
