using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace GymOneFitness.Api.OpenApi;

internal static class OpenApiEndpoint
{
    public const string Route = "/openapi/v1.json";

    public static void MapApiOpenApi(this IEndpointRouteBuilder app)
    {
        app.MapGet(Route, async (HttpContext http) =>
        {
            var services = http.RequestServices;
            var provider = services.GetService<IOpenApiDocumentProvider>()
                ?? services.GetKeyedService<IOpenApiDocumentProvider>("v1")
                ?? throw new InvalidOperationException("The OpenAPI document provider is not registered.");
            var document = await provider.GetOpenApiDocumentAsync(http.RequestAborted);
            var json = await document.SerializeAsJsonAsync(
                OpenApiSpecVersion.OpenApi3_1, http.RequestAborted);
            var node = JsonNode.Parse(json)?.AsObject()
                ?? throw new InvalidOperationException("The OpenAPI document could not be generated.");
            node["openapi"] = "3.1.0";
            return Results.Text(node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), "application/json");
        }).ExcludeFromDescription();
    }
}
