using System.Text.Json.Serialization;
using GymOneFitness.Infrastructure;
using Microsoft.AspNetCore.Http;

namespace GymOneFitness.Api.Features.GetCurrentAccount;

internal static class AccountProblemResponse
{
    public const string AuthenticationRequiredCode = "AUTHENTICATION_REQUIRED";
    public const string AccountAccessDeniedCode = "ACCOUNT_ACCESS_DENIED";

    private const string TypePrefix = "https://api.gymonefitness.co.uk/errors/";

    public static IResult AuthenticationRequired(HttpContext http) => Create(
        http,
        StatusCodes.Status401Unauthorized,
        AuthenticationRequiredCode,
        "Sign-in required",
        "Sign in to view your account.");

    public static IResult AccessDenied(HttpContext http) => Create(
        http,
        StatusCodes.Status403Forbidden,
        AccountAccessDeniedCode,
        "Access denied",
        "You do not have permission to view this account.");

    private static IResult Create(HttpContext http, int status, string code, string title, string detail)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (status == StatusCodes.Status401Unauthorized)
        {
            http.Response.Headers.WWWAuthenticate = "Bearer";
        }

        var body = new AccountProblemBody(
            TypePrefix + code.ToLowerInvariant().Replace('_', '-'),
            title,
            status,
            code,
            detail,
            TraceContext.GetTraceId(http));
        return Results.Json(body, statusCode: status, contentType: "application/problem+json");
    }

    private sealed record AccountProblemBody(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("status")] int Status,
        [property: JsonPropertyName("code")] string Code,
        [property: JsonPropertyName("detail")] string Detail,
        [property: JsonPropertyName("traceId")] string TraceId);
}
