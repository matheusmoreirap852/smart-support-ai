using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace SmartSupport.Api.Auth;

public static class Policies
{
    public const string TicketsRead = "tickets:read";
    public const string TicketsWrite = "tickets:write";
    public const string TicketsAccess = "tickets.access";
    public const string JobsRead = "jobs:read";
    public const string JobsWrite = "jobs:write";
    public const string JobsAccess = "jobs.access";

    /// <summary>
    /// Política das rotas de vagas: exige usuário identificado (oid/sub) e o escopo jobs.access
    /// (ou jobs:read/jobs:write). tickets.access também é aceito para tokens emitidos antes do escopo de vagas.
    /// </summary>
    public const string Jobs = "jobs";
}

/// <summary>
/// OAuth 2.0 / OpenID Connect: a API é um "resource server" que valida JWT Bearer.
/// Em produção, Authority aponta para o IdP (Keycloak, Entra ID, Auth0) e as chaves vêm do JWKS.
/// Em desenvolvimento, sem Authority, usa uma chave simétrica e o endpoint /auth/dev-token.
/// </summary>
public static class AuthSetup
{
    public const string DevIssuer = "smartsupport-dev";
    public const string Audience = "smartsupport-api";

    public static IServiceCollection AddSupportAuthentication(this IServiceCollection services,
        IConfiguration config, IHostEnvironment env)
    {
        var authority = config["Auth:Authority"];
        var demoMode = config.GetValue<bool>("Auth:DemoMode");
        var demoTokenKey = config["Auth:DemoTokenKey"];

        if (!env.IsDevelopment() && string.IsNullOrWhiteSpace(authority) && !demoMode)
            throw new InvalidOperationException("Auth:Authority must be configured outside Development.");

        if (demoMode && string.IsNullOrWhiteSpace(authority))
        {
            var signingKey = config["Auth:DevSigningKey"] ?? demoTokenKey;
            if (string.IsNullOrWhiteSpace(demoTokenKey) || Encoding.UTF8.GetByteCount(demoTokenKey) < 32)
                throw new InvalidOperationException("Auth:DemoTokenKey must contain at least 32 bytes when demo mode is enabled.");
            if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32)
                throw new InvalidOperationException("Auth:DevSigningKey must contain at least 32 bytes when demo mode is enabled.");
        }

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                if (!string.IsNullOrWhiteSpace(authority))
                {
                    o.Authority = authority;
                    o.Audience = config["Auth:Audience"] ?? Audience;
                    o.RequireHttpsMetadata = !env.IsDevelopment();
                }
                else
                {
                    o.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidIssuer = DevIssuer,
                        ValidAudience = Audience,
                        IssuerSigningKey = DevSigningKey(config),
                        ClockSkew = TimeSpan.FromSeconds(30)
                    };
                }
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.TicketsRead, p => p.RequireAssertion(ctx =>
                HasScope(ctx.User, Policies.TicketsRead) || HasScope(ctx.User, Policies.TicketsAccess)))
            .AddPolicy(Policies.TicketsWrite, p => p.RequireAssertion(ctx =>
                HasScope(ctx.User, Policies.TicketsWrite) || HasScope(ctx.User, Policies.TicketsAccess)))
            .AddPolicy(Policies.Jobs, p => p.RequireAssertion(ctx =>
                CurrentUser.OwnerId(ctx.User) is not null
                && (HasScope(ctx.User, Policies.JobsAccess) || HasScope(ctx.User, Policies.JobsRead)
                    || HasScope(ctx.User, Policies.JobsWrite) || HasScope(ctx.User, Policies.TicketsAccess))));

        return services;
    }

    /// <summary>Emite tokens de teste. Mapeado apenas em Development.</summary>
    public static void MapDevTokenEndpoint(this WebApplication app)
    {
        var config = app.Configuration;
        var demoMode = config.GetValue<bool>("Auth:DemoMode");
        if ((!app.Environment.IsDevelopment() && !demoMode)
            || !string.IsNullOrWhiteSpace(config["Auth:Authority"]))
            return;

        app.MapPost("/auth/dev-token", (DevTokenRequest request, IConfiguration config, HttpContext context) =>
            {
                var demoTokenKey = config["Auth:DemoTokenKey"];
                if (demoMode && !HasValidDemoTokenKey(context, demoTokenKey))
                    return Results.Unauthorized();

                var scopes = request.Scopes is { Length: > 0 } s ? s : [Policies.TicketsRead, Policies.TicketsWrite];
                var token = new JwtSecurityToken(
                    issuer: DevIssuer,
                    audience: Audience,
                    claims: [new Claim("sub", request.Subject ?? "dev-user"), new Claim("scope", string.Join(' ', scopes))],
                    expires: DateTime.UtcNow.AddHours(1),
                    signingCredentials: new SigningCredentials(DevSigningKey(config), SecurityAlgorithms.HmacSha256));

                return Results.Ok(new { access_token = new JwtSecurityTokenHandler().WriteToken(token), token_type = "Bearer", expires_in = 3600 });
            })
            .WithTags("Auth")
            .WithSummary("Gera um JWT de desenvolvimento (simula o fluxo client_credentials).");
    }

    private static bool HasScope(ClaimsPrincipal user, string scope) =>
        user.FindAll("scope")
            .Concat(user.FindAll("scp"))
            .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(scope, StringComparer.Ordinal);

    private static bool HasValidDemoTokenKey(HttpContext context, string? expectedKey)
    {
        if (string.IsNullOrWhiteSpace(expectedKey))
            return false;

        var suppliedKey = context.Request.Headers["X-Demo-Token-Key"].ToString();
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(suppliedKey),
            Encoding.UTF8.GetBytes(expectedKey));
    }

    private static SymmetricSecurityKey DevSigningKey(IConfiguration config) =>
        new(Encoding.UTF8.GetBytes(
            config["Auth:DevSigningKey"] ?? config["Auth:DemoTokenKey"] ?? "dev-only-signing-key-change-me-0123456789"));

    public sealed record DevTokenRequest(string? Subject, string[]? Scopes);
}

/// <summary>Identifica o dono dos dados de vagas: "oid" (id do usuário no Entra ID) ou, na falta dele, "sub".</summary>
public static class CurrentUser
{
    public static string? OwnerId(ClaimsPrincipal user)
    {
        var id = user.FindFirst("oid")?.Value ?? user.FindFirst("sub")?.Value;
        return string.IsNullOrWhiteSpace(id) ? null : id;
    }
}
