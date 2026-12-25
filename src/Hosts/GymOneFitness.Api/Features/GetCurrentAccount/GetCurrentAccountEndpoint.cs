using System.Security.Claims;
using GymOneFitness.Api.Authentication;
using GymOneFitness.Users.Contracts;

namespace GymOneFitness.Api.Features.GetCurrentAccount;

internal static class GetCurrentAccountEndpoint
{
    public const string Route = "/api/v1/account";

    public static void MapGetCurrentAccount(this IEndpointRouteBuilder app)
    {
        app.MapGet(Route, HandleAsync)
            .WithName("getCurrentAccount")
            .WithSummary("Read the signed-in account")
            .WithDescription(
                "Resolve the validated issuer and subject on the server and check current access. No account selector or membership is required.")
            .Produces<CurrentAccount>(StatusCodes.Status200OK, "application/json")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .RequireAuthorization();
    }

    private static async Task<IResult> HandleAsync(
        HttpContext http, IGetCurrentAccount accountLookup)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!IsCustomer(http.User))
        {
            return AccountProblemResponse.AccessDenied(http);
        }

        if (http.Items[ApiAuthentication.VerifiedIssuerItemKey] is not string issuer
            || http.Items[ApiAuthentication.VerifiedSubjectItemKey] is not string subject
            || string.IsNullOrWhiteSpace(issuer)
            || string.IsNullOrWhiteSpace(subject))
        {
            return AccountProblemResponse.AuthenticationRequired(http);
        }

        var accountId = await accountLookup.HandleAsync(issuer, subject, http.RequestAborted);
        return accountId is null
            ? AccountProblemResponse.AccessDenied(http)
            : Results.Json(
                new CurrentAccount(accountId.Value),
                statusCode: StatusCodes.Status200OK,
                contentType: "application/json");
    }

    private static bool IsCustomer(ClaimsPrincipal user) =>
        user.FindAll(ApiAuthentication.RoleClaimType)
            .Concat(user.FindAll(ClaimTypes.Role))
            .Any(claim => string.Equals(
                claim.Value, ApiAuthentication.RequiredRole, StringComparison.Ordinal));
}
