namespace GymOneFitness.Users.Contracts;

public static class FictionalUserSeed
{
    public static readonly Guid AccountId = Guid.Parse("01a27100-0000-7000-8000-000000000001");

    public const string Issuer = "https://identity.gymonefitness.example";

    public const string Subject = "fictional-foundation-user";
}

public static class UserStatus
{
    public const string Active = "active";

    public const string Suspended = "suspended";
}

public interface IUsersSeeder
{
    Task SeedFictionalUserAsync(CancellationToken cancellationToken = default);
}
