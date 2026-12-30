using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;

namespace Wreq.Api.Endpoints;

internal static class OpenApiSetup
{
    private const string Token = "token";

    /// <summary>The OpenAPI document, saying that requests need a token. This also gives Swagger UI its "Authorize" button.</summary>
    public static void AddWreqOpenApi(this IServiceCollection services) => services.AddOpenApi(o =>
    {
        o.AddDocumentTransformer((document, _, _) =>
        {
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[Token] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                Description = "The token POST /sign-in gives.",
            };
            return Task.CompletedTask;
        });
        o.AddOperationTransformer((operation, context, _) =>
        {
            if (!context.Description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
            {
                operation.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(Token, context.Document)] = [] }];
                operation.Responses ??= [];
                operation.Responses.TryAdd("401", new OpenApiResponse { Description = "Unauthorized" });
            }

            return Task.CompletedTask;
        });
    });
}
