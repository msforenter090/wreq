using Microsoft.OpenApi;

namespace Wreq.Api.Http;

/// <summary>The description of the API, and a page to try it out. Both only exist in the Development environment.</summary>
public static class OpenApi
{
    private const string TokenScheme = "Token";

    public static void AddWreqOpenApi(this IServiceCollection services) =>
        services.AddOpenApi("v1", options => options.AddDocumentTransformer((document, _, _) =>
        {
            document.Info.Title = "wreq";
            document.Info.Description = "Sign in with POST /v1/sign-in, then send the token with every request.";
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[TokenScheme] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                Description = "The token from POST /v1/sign-in, or one that was made for an agent.",
            };
            document.Security ??= [];
            document.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(TokenScheme, document)] = [],
            });
            return Task.CompletedTask;
        }));

    public static void UseWreqSwagger(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            return;
        }

        app.MapOpenApi().AllowAnonymous();

        // This answers before anybody asks for a token, so the page can be opened without one.
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/openapi/v1.json", "wreq v1");
            options.DocumentTitle = "wreq API";
        });
    }
}
