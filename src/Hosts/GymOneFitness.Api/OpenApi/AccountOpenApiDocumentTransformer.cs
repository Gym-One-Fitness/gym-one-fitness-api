using System.Text.Json.Nodes;
using GymOneFitness.Api.Features.GetCurrentAccount;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace GymOneFitness.Api.OpenApi;

internal sealed class AccountOpenApiDocumentTransformer : IOpenApiDocumentTransformer
{
    private const string SecuritySchemeId = "gymAccessToken";
    private const string NoStoreHeaderId = "NoStore";
    private const string ProblemMediaType = "application/problem+json";
    private const string JsonMediaType = "application/json";

    public Task TransformAsync(
        OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Info = new OpenApiInfo
        {
            Title = "Gym One Fitness API",
            Version = "1.0.0",
            Description = "Approved minimal v0.1 Foundation account contract. Use fictional accounts only. API #8 verifies runtime behaviour; clients pin a recorded docs revision."
        };
        document.Servers?.Clear();
        document.Tags?.Clear();

        var components = document.Components ??= new OpenApiComponents();
        components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        components.Headers ??= new Dictionary<string, IOpenApiHeader>();
        components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        components.Schemas.Clear();
        components.Headers.Clear();
        components.SecuritySchemes.Clear();

        components.SecuritySchemes[SecuritySchemeId] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Gym API access token issued by the trusted Duende authority."
        };
        components.Headers[NoStoreHeaderId] = new OpenApiHeader
        {
            Description = "Prevents caching or storing account responses, including errors.",
            Required = true,
            Schema = StringConstSchema("no-store")
        };

        components.Schemas["CurrentAccount"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            AdditionalPropertiesAllowed = false,
            MaxProperties = 1,
            Required = new HashSet<string> { "accountId" },
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["accountId"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Format = "uuid",
                    Description = "Opaque gym user identifier, stable across clients and linked sign-in methods within this environment."
                }
            }
        };
        components.Schemas["ProblemDetails"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            AdditionalPropertiesAllowed = false,
            Required = new HashSet<string> { "type", "title", "status", "code", "detail", "traceId" },
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["type"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uri" },
                ["title"] = new OpenApiSchema { Type = JsonSchemaType.String, MinLength = 1 },
                ["status"] = new OpenApiSchema { Type = JsonSchemaType.Integer },
                ["code"] = new OpenApiSchema { Type = JsonSchemaType.String, MinLength = 1 },
                ["detail"] = new OpenApiSchema { Type = JsonSchemaType.String, MinLength = 1 },
                ["traceId"] = new OpenApiSchema { Type = JsonSchemaType.String, MinLength = 1 }
            }
        };
        components.Schemas["AuthenticationRequired"] = ProblemSchema(
            document,
            "https://api.gymonefitness.co.uk/errors/authentication-required",
            401,
            AccountProblemResponse.AuthenticationRequiredCode);
        components.Schemas["AccountAccessDenied"] = ProblemSchema(
            document,
            "https://api.gymonefitness.co.uk/errors/account-access-denied",
            403,
            AccountProblemResponse.AccountAccessDeniedCode);

        var path = document.Paths?[GetCurrentAccountEndpoint.Route]
            ?? throw new InvalidOperationException("The account OpenAPI path is not registered.");
        var operation = path.Operations?[HttpMethod.Get]
            ?? throw new InvalidOperationException("The account OpenAPI operation is not registered.");
        operation.Tags?.Clear();
        operation.OperationId = "getCurrentAccount";
        operation.Summary = "Read the signed-in account";
        operation.Description =
            "Resolve the validated issuer and subject on the server and check current access. No account selector or membership is required.";
        operation.Parameters = new List<IOpenApiParameter>();
        operation.RequestBody = null;
        operation.Security = new List<OpenApiSecurityRequirement>
        {
            new()
            {
                [new OpenApiSecuritySchemeReference(SecuritySchemeId, document, null)] = []
            }
        };
        var responses = new OpenApiResponses
        {
            ["200"] = new OpenApiResponse
            {
                Description = "Returns only the opaque accountId for the authenticated caller, with Cache-Control: no-store.",
                Headers = new Dictionary<string, IOpenApiHeader>
                {
                    ["Cache-Control"] = new OpenApiHeaderReference(NoStoreHeaderId, document, null)
                },
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    [JsonMediaType] = new OpenApiMediaType
                    {
                        Schema = new OpenApiSchemaReference("CurrentAccount", document, null),
                        Example = new JsonObject
                        {
                            ["accountId"] = "01a27100-0000-7000-8000-000000000001"
                        }
                    }
                }
            },
            ["401"] = ProblemResponse(
                document,
                "Missing, expired or invalid bearer token; RFC 9457 body with Cache-Control: no-store and a Bearer challenge.",
                "AuthenticationRequired",
                "Sign-in required",
                401,
                AccountProblemResponse.AuthenticationRequiredCode,
                "Sign in to view your account.",
                "16870fc6a99941a294727d26c550aeb1",
                includeBearerChallenge: true),
            ["403"] = ProblemResponse(
                document,
                "Valid token without current account access; RFC 9457 body with Cache-Control: no-store.",
                "AccountAccessDenied",
                "Access denied",
                403,
                AccountProblemResponse.AccountAccessDeniedCode,
                "You do not have permission to view this account.",
                "102d7dc690ca440a910f9814745e25b8",
                includeBearerChallenge: false)
        };
        operation.Responses = responses;
        return Task.CompletedTask;
    }

    private static OpenApiSchema StringConstSchema(string value) => new()
    {
        Type = JsonSchemaType.String,
        Const = value
    };

    private static OpenApiSchema ConstOnlyStringSchema(string value) => new()
    {
        Const = value
    };

    private static OpenApiSchema ConstOnlyIntegerSchema(int value) => new()
    {
        Extensions = new Dictionary<string, IOpenApiExtension>
        {
            ["const"] = new JsonNodeExtension(JsonValue.Create(value))
        }
    };

    private static OpenApiSchema ProblemSchema(
        OpenApiDocument document, string type, int status, string code) => new()
        {
            AllOf = new List<IOpenApiSchema>
        {
            new OpenApiSchemaReference("ProblemDetails", document, null),
            new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Properties = new Dictionary<string, IOpenApiSchema>
                {
                    ["type"] = ConstOnlyStringSchema(type),
                    ["status"] = ConstOnlyIntegerSchema(status),
                    ["code"] = ConstOnlyStringSchema(code)
                }
            }
        }
        };

    private static OpenApiResponse ProblemResponse(
        OpenApiDocument document,
        string description,
        string schemaId,
        string title,
        int status,
        string code,
        string detail,
        string traceId,
        bool includeBearerChallenge)
    {
        var headers = new Dictionary<string, IOpenApiHeader>
        {
            ["Cache-Control"] = new OpenApiHeaderReference(NoStoreHeaderId, document, null)
        };
        if (includeBearerChallenge)
        {
            headers["WWW-Authenticate"] = new OpenApiHeader
            {
                Required = true,
                Schema = StringConstSchema("Bearer")
            };
        }

        return new OpenApiResponse
        {
            Description = description,
            Headers = headers,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                [ProblemMediaType] = new OpenApiMediaType
                {
                    Schema = new OpenApiSchemaReference(schemaId, document, null),
                    Example = new JsonObject
                    {
                        ["type"] = "https://api.gymonefitness.co.uk/errors/" + code.ToLowerInvariant().Replace('_', '-'),
                        ["title"] = title,
                        ["status"] = status,
                        ["code"] = code,
                        ["detail"] = detail,
                        ["traceId"] = traceId
                    }
                }
            }
        };
    }
}
