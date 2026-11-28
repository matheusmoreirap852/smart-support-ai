using Microsoft.OpenApi;

namespace SmartSupport.Api.OpenApi;

public static class OpenApiSetup
{
    public const string BearerScheme = "Bearer";

    /// <summary>
    /// Declara o esquema JWT Bearer no documento OpenAPI, para que o Scalar mostre o campo
    /// de token e envie o header Authorization no "Test Request".
    /// </summary>
    public static IServiceCollection AddSupportOpenApi(this IServiceCollection services) =>
        services.AddOpenApi(o => o.AddDocumentTransformer((document, _, _) =>
        {
            document.Info.Title = "SmartSupport AI API";
            document.Info.Description =
                "Tickets de suporte com triagem por IA. Para testar: chame POST /auth/dev-token, " +
                "copie o access_token e cole em Authorize (Swagger) ou Authentication > Bearer Token (Scalar). " +
                "Para Postman, importe a pasta /postman do repositório ou a URL /openapi/v1.json.";

            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[BearerScheme] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Token JWT (OAuth 2.0). Em Development, gere um em POST /auth/dev-token."
            };

            document.Security =
            [
                new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(BearerScheme, document)] = [] }
            ];

            // Sem servidores fixos: o Scalar usa a origem atual, funcionando tanto
            // direto na API (5080) quanto atrás do Gateway (5000), sem problema de CORS.
            document.Servers = [];
            return Task.CompletedTask;
        }));
}
