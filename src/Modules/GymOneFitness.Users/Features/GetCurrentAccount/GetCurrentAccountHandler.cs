using GymOneFitness.Users.Contracts;
using GymOneFitness.Users.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GymOneFitness.Users.Features.GetCurrentAccount;

internal sealed class GetCurrentAccountHandler(UsersDbContext dbContext) : IGetCurrentAccount
{
    public async Task<Guid?> HandleAsync(
        string issuer, string subject, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(issuer);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);

        return await dbContext.Users
            .AsNoTracking()
            .Where(user => user.Issuer == issuer
                && user.Subject == subject
                && user.Status == UserStatus.Active)
            .Select(user => (Guid?)user.Id)
            .SingleOrDefaultAsync(cancellationToken);
    }
}
