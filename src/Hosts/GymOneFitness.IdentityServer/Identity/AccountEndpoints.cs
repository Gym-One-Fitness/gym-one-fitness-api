using System.Net;
using System.Text;
using Duende.IdentityServer.Models;
using Duende.IdentityServer.Services;
using GymOneFitness.Presentation;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace GymOneFitness.IdentityServer.Identity;

internal static class AccountEndpoints
{
    internal const string LoginPath = "/Account/Login";
    internal const string LogoutPath = "/Account/Logout";
    internal const string ErrorPath = "/Account/Error";

    public static void MapAccountEndpoints(this WebApplication app)
    {
        app.MapGet(LoginPath, GetLogin);
        app.MapPost(LoginPath, PostLogin);
        app.MapGet(LogoutPath, GetLogout);
        app.MapGet(ErrorPath, GetError);
    }

    private static async Task<IResult> GetError(
        HttpContext http, string? errorId, IIdentityServerInteractionService interaction)
    {
        var error = string.IsNullOrWhiteSpace(errorId)
            ? null
            : await interaction.GetErrorContextAsync(errorId, http.RequestAborted);
        var code = error?.Error ?? "request_failed";
        var description = error?.ErrorDescription ?? "The request could not be completed.";
        http.Response.Headers.CacheControl = "no-store";
        return Results.Content(
            "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Sign-in error</title></head>" +
            $"<body><main><h1>Sign-in error</h1><p role=\"alert\">{WebUtility.HtmlEncode(code)}: " +
            $"{WebUtility.HtmlEncode(description)}</p></main></body></html>",
            "text/html; charset=utf-8");
    }

    private static IResult GetLogin(HttpContext http, string? returnUrl, IAntiforgery antiforgery)
    {
        var tokens = antiforgery.GetAndStoreTokens(http);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Content(
            RenderLoginPage(returnUrl ?? string.Empty, null, tokens.RequestToken ?? string.Empty),
            "text/html; charset=utf-8");
    }

    private static async Task<IResult> PostLogin(
        HttpContext http,
        IAntiforgery antiforgery,
        SignInManager<ApplicationUser> signInManager,
        IIdentityServerInteractionService interaction)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(http);
        }
        catch (AntiforgeryValidationException)
        {
            throw new InvalidRequestException("The request could not be verified.");
        }

        var form = await http.Request.ReadFormAsync(http.RequestAborted);
        var username = form["username"].ToString();
        var password = form["password"].ToString();
        var returnUrl = form["returnUrl"].ToString();
        if (!IsLocalReturnUrl(returnUrl)
            || await interaction.GetAuthorizationContextAsync(returnUrl, http.RequestAborted) is null)
        {
            throw new InvalidRequestException("The login return URL is invalid.");
        }

        if (!string.IsNullOrWhiteSpace(username) && !string.IsNullOrWhiteSpace(password))
        {
            var result = await signInManager.PasswordSignInAsync(
                username, password, isPersistent: false, lockoutOnFailure: false);
            if (result.Succeeded)
            {
                return Results.Redirect(returnUrl);
            }
        }

        var tokens = antiforgery.GetAndStoreTokens(http);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Content(
            RenderLoginPage(returnUrl, "Invalid username or password.", tokens.RequestToken ?? string.Empty),
            "text/html; charset=utf-8");
    }

    private static async Task<IResult> GetLogout(
        HttpContext http,
        string? logoutId,
        IIdentityServerInteractionService interaction,
        SignInManager<ApplicationUser> signInManager,
        IPersistedGrantService persistedGrantService,
        IUserSession userSession,
        ILoggerFactory loggerFactory)
    {
        var cancellationToken = http.RequestAborted;
        if (string.IsNullOrWhiteSpace(logoutId) && http.User.Identity?.IsAuthenticated == true)
        {
            logoutId = await interaction.CreateLogoutContextAsync(cancellationToken);
        }

        var context = string.IsNullOrWhiteSpace(logoutId)
            ? null
            : await interaction.GetLogoutContextAsync(logoutId, cancellationToken);
        var sessionId = context?.SessionId ?? await userSession.GetSessionIdAsync(cancellationToken);
        var user = await userSession.GetUserAsync(cancellationToken);
        var subject = context?.SubjectId ?? user?.FindFirst("sub")?.Value;
        if (!string.IsNullOrWhiteSpace(subject) && !string.IsNullOrWhiteSpace(sessionId))
        {
            await persistedGrantService.RemoveAllGrantsAsync(
                subject, cancellationToken, clientId: null, sessionId: sessionId);
        }

        await signInManager.SignOutAsync();
        var logger = loggerFactory.CreateLogger("GymOneFitness.IdentityServer.Account");
        logger.LogInformation("Fictional account signed out with session grants revoked: {Revoked}", !string.IsNullOrWhiteSpace(subject));

        if (!string.IsNullOrWhiteSpace(context?.PostLogoutRedirectUri))
        {
            var redirect = context.PostLogoutRedirectUri;
            if (context.Parameters?["state"] is { Length: > 0 } state)
            {
                redirect = QueryHelpers.AddQueryString(redirect, "state", state);
            }

            return Results.Redirect(redirect);
        }

        http.Response.Headers.CacheControl = "no-store";
        return Results.Content(
            "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Signed out</title></head>" +
            "<body><main><h1>Signed out</h1><p>You have been signed out of Gym One Fitness.</p></main></body></html>",
            "text/html; charset=utf-8");
    }

    private static bool IsLocalReturnUrl(string? value) =>
        !string.IsNullOrEmpty(value)
        && value.StartsWith("/", StringComparison.Ordinal)
        && !value.StartsWith("//", StringComparison.Ordinal)
        && !value.StartsWith("/\\", StringComparison.Ordinal);

    private static string RenderLoginPage(string returnUrl, string? error, string antiforgeryToken)
    {
        var builder = new StringBuilder();
        builder.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">")
            .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">")
            .Append("<title>Sign in</title></head><body><main>")
            .Append("<h1>Sign in to Gym One Fitness</h1>");
        if (!string.IsNullOrEmpty(error))
        {
            builder.Append("<p role=\"alert\">").Append(WebUtility.HtmlEncode(error)).Append("</p>");
        }

        builder.Append("<form method=\"post\" action=\"").Append(LoginPath).Append("\">")
            .Append("<input type=\"hidden\" name=\"__RequestVerificationToken\" value=\"")
            .Append(WebUtility.HtmlEncode(antiforgeryToken)).Append("\">")
            .Append("<input type=\"hidden\" name=\"returnUrl\" value=\"")
            .Append(WebUtility.HtmlEncode(returnUrl)).Append("\">")
            .Append("<p><label for=\"username\">Username</label>")
            .Append("<input id=\"username\" name=\"username\" autocomplete=\"username\" required></p>")
            .Append("<p><label for=\"password\">Password</label>")
            .Append("<input id=\"password\" name=\"password\" type=\"password\" autocomplete=\"current-password\" required></p>")
            .Append("<button type=\"submit\">Sign in</button></form></main></body></html>");
        return builder.ToString();
    }
}
