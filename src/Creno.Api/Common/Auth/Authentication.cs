using System.Security.Claims;
using System.Text.Encodings.Web;
using Creno.Api.Common.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Creno.Api.Common.Auth;

public static class Policies
{
    /// <summary>Appels serveur-à-serveur (BFF du portail, orchestrateur) vers l'API de réservation.</summary>
    public const string Booking = "Booking";

    /// <summary>Utilisateurs du dashboard (agents et gestionnaires).</summary>
    public const string Admin = "Admin";
}

public sealed class AuthOptions
{
    public const string Section = "Auth";

    /// <summary>
    /// <c>Dev</c> : clé API + en-tête d'utilisateur simulé (développement seulement).
    /// <c>ApiKey</c> : clé API pour l'API de réservation (appelée par le BFF d'un portail) ; l'administration (<c>/api/admin/*</c>) est DÉSACTIVÉE.
    /// <c>Entra</c> : JWT Bearer Entra ID.
    /// </summary>
    public string Mode { get; set; } = "Entra";

    public List<ApiKeyEntry> ApiKeys { get; set; } = [];

    // Mode Entra
    public string Authority { get; set; } = "";
    public string Audience { get; set; } = "";

    /// <summary>Rôle d'application Entra exigé des appelants serveur-à-serveur (Client Credentials).</summary>
    public string BookingRole { get; set; } = "Creno.Booking";
}

public sealed class ApiKeyEntry
{
    public string Name { get; set; } = "";
    public string Key { get; set; } = "";
}

public static class AuthExtensions
{
    public const string ApiKeyScheme = "ApiKey";
    public const string DevUserScheme = "DevUser";
    public const string UserClaim = "preferred_username";

    /// <summary>
    /// Mode <c>Dev</c> : <c>X-Api-Key</c> pour <c>/api/*</c>, <c>X-Dev-User: upn</c> pour <c>/api/admin/*</c>.
    /// Mode <c>ApiKey</c> : <c>X-Api-Key</c> (clé longue, fournie par la configuration du serveur) ; aucune route d'administration.
    /// Mode <c>Entra</c> : JWT Bearer ; le rôle <c>Creno.Booking</c> ouvre l'API de réservation, un jeton d'utilisateur ouvre le dashboard.
    /// </summary>
    public static IServiceCollection AddCrenoAuth(this IServiceCollection services, IConfiguration configuration, IHostEnvironment env)
    {
        var options = configuration.GetSection(AuthOptions.Section).Get<AuthOptions>() ?? new AuthOptions();
        services.AddOptions<AuthOptions>().Bind(configuration.GetSection(AuthOptions.Section));

        var dev = options.Mode.Equals("Dev", StringComparison.OrdinalIgnoreCase);
        var cleSeulement = options.Mode.Equals("ApiKey", StringComparison.OrdinalIgnoreCase);
        if (dev && !env.IsDevelopment())
            throw new InvalidOperationException("Auth:Mode=Dev est réservé à l'environnement Development.");

        var auth = services.AddAuthentication();
        if (dev)
        {
            auth.AddScheme<AuthenticationSchemeOptions, ApiKeyHandler>(ApiKeyScheme, null)
                .AddScheme<AuthenticationSchemeOptions, DevUserHandler>(DevUserScheme, null);
            services.AddAuthorizationBuilder()
                .AddPolicy(Policies.Booking, p => p.AddAuthenticationSchemes(ApiKeyScheme).RequireAuthenticatedUser())
                .AddPolicy(Policies.Admin, p => p.AddAuthenticationSchemes(DevUserScheme).RequireAuthenticatedUser());
        }
        else if (cleSeulement)
        {
            // Une clé faible ou absente rendrait l'API de réservation publique : on refuse de démarrer.
            if (options.ApiKeys.Count == 0 || options.ApiKeys.Any(k => string.IsNullOrWhiteSpace(k.Name) || k.Key.Length < 24))
                throw new InvalidOperationException("Auth:ApiKeys est obligatoire en mode ApiKey (Name et Key d'au moins 24 caractères).");

            auth.AddScheme<AuthenticationSchemeOptions, ApiKeyHandler>(ApiKeyScheme, null);
            services.AddAuthorizationBuilder()
                .AddPolicy(Policies.Booking, p => p.AddAuthenticationSchemes(ApiKeyScheme).RequireAuthenticatedUser())
                // Administration désactivée : aucune identité ne la satisfait (403 / 401), même avec une clé valide.
                .AddPolicy(Policies.Admin, p => p.AddAuthenticationSchemes(ApiKeyScheme).RequireAssertion(_ => false));
        }
        else
        {
            if (string.IsNullOrWhiteSpace(options.Authority) || string.IsNullOrWhiteSpace(options.Audience))
                throw new InvalidOperationException("Auth:Authority et Auth:Audience sont obligatoires en mode Entra.");

            auth.AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, jwt =>
            {
                jwt.Authority = options.Authority;
                jwt.TokenValidationParameters = new TokenValidationParameters { ValidAudience = options.Audience, NameClaimType = UserClaim };
                jwt.MapInboundClaims = false; // garde « roles », « preferred_username » tels quels
            });
            services.AddAuthorizationBuilder()
                .AddPolicy(Policies.Booking, p => p.RequireAuthenticatedUser().RequireClaim("roles", options.BookingRole))
                .AddPolicy(Policies.Admin, p => p.RequireAuthenticatedUser().RequireClaim(UserClaim));
        }

        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddHttpContextAccessor();
        return services;
    }

    public static string? GetUserId(this ClaimsPrincipal principal)
        => principal.FindFirstValue(UserClaim) ?? principal.FindFirstValue("upn") ?? principal.FindFirstValue(ClaimTypes.Upn);
}

/// <summary>Clé API serveur-à-serveur, comparée en temps constant.</summary>
public sealed class ApiKeyHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> schemeOptions, ILoggerFactory logger, UrlEncoder encoder, IOptions<AuthOptions> auth)
    : AuthenticationHandler<AuthenticationSchemeOptions>(schemeOptions, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Api-Key", out var provided) || string.IsNullOrEmpty(provided))
            return Task.FromResult(AuthenticateResult.NoResult());

        var match = auth.Value.ApiKeys.FirstOrDefault(k =>
            !string.IsNullOrEmpty(k.Key) && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(k.Key), System.Text.Encoding.UTF8.GetBytes(provided.ToString())));
        if (match is null) return Task.FromResult(AuthenticateResult.Fail("Clé API invalide."));

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, match.Name)], Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}

/// <summary>Développement local seulement : l'utilisateur du dashboard est donné par l'en-tête <c>X-Dev-User</c>.</summary>
public sealed class DevUserHandler(IOptionsMonitor<AuthenticationSchemeOptions> schemeOptions, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(schemeOptions, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var upn = Request.Headers["X-Dev-User"].ToString();
        if (string.IsNullOrWhiteSpace(upn)) return Task.FromResult(AuthenticateResult.NoResult());

        var identity = new ClaimsIdentity([new Claim(AuthExtensions.UserClaim, upn.Trim())], Scheme.Name, AuthExtensions.UserClaim, null);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}

public interface ICurrentUser
{
    /// <summary>UPN / courriel de l'utilisateur (claim <c>preferred_username</c>), ou <c>null</c> si anonyme.</summary>
    string? UserId { get; }
}

public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string? UserId => accessor.HttpContext?.User.GetUserId();
}

/// <summary>
/// Garde-fou de cloisonnement : sur <c>/api/admin/equipes/{equipeId}/...</c>, l'utilisateur doit être membre de l'équipe
/// (et gestionnaire pour les écritures). Sans cela, aucun accès aux profils, bureaux ou rendez-vous de cette équipe.
/// </summary>
public sealed class EquipeGuardFilter(bool requireGestionnaire) : IEndpointFilter
{
    public const string RoleItem = "creno.equipe.role";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!int.TryParse(http.GetRouteValue("equipeId")?.ToString(), out var equipeId))
            return Results.Problem(statusCode: 400, title: "Identifiant d'équipe invalide.");

        var user = http.RequestServices.GetRequiredService<ICurrentUser>().UserId;
        if (user is null) return Results.Problem(statusCode: 401, title: "Utilisateur non identifié.");

        var db = http.RequestServices.GetRequiredService<CrenoDbContext>();
        var role = await db.EquipeMembres.AsNoTracking()
            .Where(m => m.EquipeId == equipeId && m.EntraUserId == user)
            .Select(m => (RoleMembre?)m.Role).FirstOrDefaultAsync(http.RequestAborted);

        if (role is null)
            return Results.Problem(statusCode: 403, title: "Accès refusé", detail: "Vous n'êtes pas membre de cette équipe.");
        if (requireGestionnaire && role != RoleMembre.Gestionnaire)
            return Results.Problem(statusCode: 403, title: "Accès refusé", detail: "Cette action est réservée aux gestionnaires de l'équipe.");

        http.Items[RoleItem] = role.Value;
        return await next(context);
    }
}

public static class AdminRouting
{
    /// <summary>Groupe <c>/api/admin/equipes/{equipeId}</c> protégé par authentification et par le garde-fou d'équipe.</summary>
    public static RouteGroupBuilder MapEquipeGroup(this IEndpointRouteBuilder app, bool requireGestionnaire)
        => app.MapGroup("/api/admin/equipes/{equipeId:int}")
            .RequireAuthorization(Policies.Admin)
            .AddEndpointFilter(new EquipeGuardFilter(requireGestionnaire))
            .WithTags("Admin");
}
