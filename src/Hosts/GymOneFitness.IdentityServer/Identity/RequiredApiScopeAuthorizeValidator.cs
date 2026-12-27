using Duende.IdentityServer.Validation;
using GymOneFitness.IdentityServer.Configuration;
using Microsoft.Extensions.Options;

namespace GymOneFitness.IdentityServer.Identity;

internal sealed class RequiredApiScopeAuthorizeValidator(IOptions<IdentityAuthorityOptions> options)
    : ICustomAuthorizeRequestValidator
{
    public Task ValidateAsync(CustomAuthorizeRequestValidationContext context, CancellationToken cancellationToken)
    {
        var request = context.Result?.ValidatedRequest;
        if (request is null)
        {
            return Task.CompletedTask;
        }

        if (!request.RequestedScopes.Contains(options.Value.ApiScope, StringComparer.Ordinal))
        {
            context.Result = new AuthorizeRequestValidationResult(
                request, "invalid_scope", "The configured API scope is required.");
        }

        return Task.CompletedTask;
    }
}
