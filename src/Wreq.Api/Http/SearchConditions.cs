using Microsoft.OpenApi;

namespace Wreq.Api.Http;

/// <summary>
/// The services read the conditions of a search themselves. So they can refuse one that does not exist, which a bound parameter
/// would ignore.
/// </summary>
public static class SearchConditions
{
    public static IReadOnlyList<KeyValuePair<string, string>> ReadConditions(this HttpRequest request) =>
    [
        .. request.Query.SelectMany(
            parameter => parameter.Value, (parameter, value) => KeyValuePair.Create(parameter.Key, value ?? "")),
    ];

    /// <summary>The description of the API does not know the conditions by itself.</summary>
    public static RouteHandlerBuilder WithConditions(
        this RouteHandlerBuilder endpoint, string description, params (string Name, string Description)[] conditions) =>
        endpoint.AddOpenApiOperationTransformer((operation, _, _) =>
        {
            operation.Description = description;
            operation.Parameters ??= [];
            foreach (var condition in conditions)
            {
                operation.Parameters.Add(new OpenApiParameter
                {
                    Name = condition.Name,
                    In = ParameterLocation.Query,
                    Description = condition.Description,
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                });
            }

            return Task.CompletedTask;
        });
}
