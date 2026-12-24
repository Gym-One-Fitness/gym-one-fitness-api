using GymOneFitness.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GymOneFitness.Presentation;

internal static class ProblemCatalog
{
    private const string TypePrefix = "https://api.gymonefitness.co.uk/errors/";

    public static (string Code, string Title, string Detail) ForStatus(int status) => status switch
    {
        StatusCodes.Status400BadRequest => (
            "INVALID_REQUEST", "Invalid request", "The request is malformed or contains an invalid value."),
        StatusCodes.Status401Unauthorized => (
            "AUTHENTICATION_REQUIRED", "Authentication required", "Sign in to continue."),
        StatusCodes.Status403Forbidden => (
            "ACCOUNT_ACCESS_DENIED", "Access denied", "You do not have permission to perform this action."),
        StatusCodes.Status404NotFound => (
            "RESOURCE_NOT_FOUND", "Not found", "The requested resource was not found."),
        StatusCodes.Status405MethodNotAllowed => (
            "METHOD_NOT_ALLOWED", "Method not allowed", "The request method is not allowed for this resource."),
        StatusCodes.Status409Conflict => (
            "CONFLICT", "Conflict", "The request conflicts with the current state."),
        StatusCodes.Status422UnprocessableEntity => (
            "VALIDATION_FAILED", "Validation failed", "The request could not be validated."),
        StatusCodes.Status429TooManyRequests => (
            "RATE_LIMITED", "Too many requests", "Too many requests. Try again later."),
        StatusCodes.Status500InternalServerError => (
            "INTERNAL_ERROR", "Internal server error", "An unexpected error occurred."),
        _ => ($"HTTP_{status}", "Request failed", "The request could not be completed."),
    };

    public static string TypeFor(string code) =>
        TypePrefix + code.ToLowerInvariant().Replace('_', '-');
}

public static class ApiProblemDetailsExtensions
{
    public static IServiceCollection AddApiProblemDetails(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = context =>
            {
                var http = context.HttpContext;
                var status = context.ProblemDetails.Status ?? http.Response.StatusCode;
                if (status < 400)
                {
                    status = StatusCodes.Status500InternalServerError;
                }

                var fallback = ProblemCatalog.ForStatus(status);
                context.ProblemDetails.Status = status;
                context.ProblemDetails.Title ??= fallback.Title;
                context.ProblemDetails.Detail ??= fallback.Detail;
                context.ProblemDetails.Type ??= ProblemCatalog.TypeFor(fallback.Code);
                context.ProblemDetails.Instance ??= http.Request.Path.Value;
                context.ProblemDetails.Extensions.TryAdd("code", fallback.Code);
                context.ProblemDetails.Extensions["traceId"] = TraceContext.GetTraceId(http);
            };
        });
        services.AddExceptionHandler<ApiExceptionHandler>();
        return services;
    }

    public static IApplicationBuilder UseApiProblemDetails(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseRequestTracing();
        app.UseExceptionHandler();
        app.UseStatusCodePages(async context =>
        {
            var http = context.HttpContext;
            if (http.Response.HasStarted)
            {
                return;
            }

            var status = http.Response.StatusCode;
            var fallback = ProblemCatalog.ForStatus(status);
            var problem = CreateProblem(http, status, fallback.Code, fallback.Title, fallback.Detail);
            await Results.Problem(problem).ExecuteAsync(http);
        });
        return app;
    }

    internal static ProblemDetails CreateProblem(
        HttpContext http, int status, string code, string title, string detail)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Type = ProblemCatalog.TypeFor(code),
            Instance = http.Request.Path.Value,
        };
        problem.Extensions["code"] = code;
        problem.Extensions["traceId"] = TraceContext.GetTraceId(http);
        return problem;
    }
}

internal sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (httpContext.Response.HasStarted)
        {
            return false;
        }

        var traceId = TraceContext.GetTraceId(httpContext);
        int status;
        string code;
        string title;
        string detail;

        switch (exception)
        {
            case ApiException api:
                (status, code, title, detail) = (api.StatusCode, api.Code, api.Title, api.Detail);
                logger.LogWarning(
                    "API request failed with {Code} and {StatusCode} for trace {TraceId}",
                    code, status, traceId);
                break;
            case BadHttpRequestException badRequest:
                status = badRequest.StatusCode is >= 400 and <= 599
                    ? badRequest.StatusCode
                    : StatusCodes.Status400BadRequest;
                (code, title, detail) = ProblemCatalog.ForStatus(status);
                logger.LogWarning(
                    "API request was malformed with {StatusCode} for trace {TraceId}",
                    status, traceId);
                break;
            case UnauthorizedAccessException:
                (status, code, title, detail) = (
                    StatusCodes.Status403Forbidden,
                    "ACCOUNT_ACCESS_DENIED",
                    "Access denied",
                    "You do not have permission to perform this action.");
                logger.LogWarning(
                    "API request was denied with {Code} for trace {TraceId}", code, traceId);
                break;
            default:
                status = StatusCodes.Status500InternalServerError;
                (code, title, detail) = ProblemCatalog.ForStatus(status);
                logger.LogError(
                    exception,
                    "Unhandled {ExceptionType} for trace {TraceId}",
                    exception.GetType().FullName, traceId);
                break;
        }

        if (status == StatusCodes.Status401Unauthorized)
        {
            httpContext.Response.Headers.WWWAuthenticate = "Bearer";
        }

        var problem = ApiProblemDetailsExtensions.CreateProblem(httpContext, status, code, title, detail);
        await Results.Problem(problem).ExecuteAsync(httpContext);
        return true;
    }
}
