using Microsoft.AspNetCore.Http;

namespace GymOneFitness.Presentation;

public class ApiException(
    string code, string title, string detail, int statusCode, Exception? innerException = null)
    : Exception(title, innerException)
{
    public string Code { get; } = Validate(code, nameof(code));

    public string Title { get; } = Validate(title, nameof(title));

    public string Detail { get; } = Validate(detail, nameof(detail));

    public int StatusCode { get; } = statusCode is >= 400 and <= 599
        ? statusCode
        : throw new ArgumentOutOfRangeException(nameof(statusCode));

    private static string Validate(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        return value;
    }
}

public sealed class InvalidRequestException(string detail = "The request is malformed or contains an invalid value.")
    : ApiException("INVALID_REQUEST", "Invalid request", detail, StatusCodes.Status400BadRequest);

public sealed class ValidationException(string detail = "The request could not be validated.")
    : ApiException("VALIDATION_FAILED", "Validation failed", detail, StatusCodes.Status422UnprocessableEntity);

public sealed class AuthenticationRequiredException(string detail = "Sign in to continue.")
    : ApiException("AUTHENTICATION_REQUIRED", "Authentication required", detail, StatusCodes.Status401Unauthorized);

public sealed class AccessDeniedException(string detail = "You do not have permission to perform this action.")
    : ApiException("ACCOUNT_ACCESS_DENIED", "Access denied", detail, StatusCodes.Status403Forbidden);

public sealed class ResourceNotFoundException(string detail = "The requested resource was not found.")
    : ApiException("RESOURCE_NOT_FOUND", "Not found", detail, StatusCodes.Status404NotFound);

public sealed class ConflictException(
    string detail = "The request conflicts with the current state.",
    string code = "CONFLICT",
    string title = "Conflict")
    : ApiException(code, title, detail, StatusCodes.Status409Conflict);
