using Duende.IdentityServer;
using Duende.IdentityServer.Models;
using Duende.IdentityServer.Services;
using Duende.IdentityServer.Stores;
using Duende.IdentityServer.Stores.Serialization;
using Duende.IdentityServer.Validation;
using Microsoft.Extensions.Options;

namespace GymOneFitness.IdentityServer.Identity;

internal sealed class RefreshTokenChainService(
    IRefreshTokenStore refreshTokenStore,
    IProfileService profileService,
    TimeProvider timeProvider,
    PersistentGrantOptions persistentGrantOptions,
    ILogger<DefaultRefreshTokenService> defaultLogger,
    IPersistedGrantStore persistedGrantStore,
    ILogger<RefreshTokenChainService> logger)
    : DefaultRefreshTokenService(
        refreshTokenStore, profileService, timeProvider, persistentGrantOptions, defaultLogger)
{
    public override async Task<TokenValidationResult> ValidateRefreshTokenAsync(
        string tokenHandle, Client client, CancellationToken ct)
    {
        var existing = await RefreshTokenStore.GetRefreshTokenAsync(tokenHandle, ct);
        if (existing is { ConsumedTime: not null }
            && string.Equals(existing.ClientId, client.ClientId, StringComparison.Ordinal)
            && !string.IsNullOrWhiteSpace(existing.SubjectId)
            && !string.IsNullOrWhiteSpace(existing.SessionId))
        {
            await RevokeRefreshChainAsync(existing, ct);
        }

        return await base.ValidateRefreshTokenAsync(tokenHandle, client, ct);
    }

    private async Task RevokeRefreshChainAsync(RefreshToken token, CancellationToken ct)
    {
        var filter = new PersistedGrantFilter
        {
            SubjectId = token.SubjectId,
            ClientId = token.ClientId,
            SessionId = token.SessionId,
            Type = IdentityServerConstants.PersistedGrantTypes.RefreshToken
        };
        var grants = await persistedGrantStore.GetAllAsync(filter, ct);
        if (grants.Count > 0)
        {
            await persistedGrantStore.RemoveAllAsync(filter, ct);
        }

        logger.LogWarning(
            "Refresh token replay detected for client {ClientId}; revoked {GrantCount} grants for the affected session",
            token.ClientId, grants.Count);
    }
}
