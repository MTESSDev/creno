using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace Creno.DemoPortalBff;

public sealed class DemoOptions
{
    public const string Section = "Demo";

    public bool Enabled { get; set; }

    public List<DemoClient> Clients { get; set; } = [];
}

/// <summary>Faux client connecté au portail (la vraie authentification est celle du portail hôte).</summary>
public sealed class DemoClient
{
    public string Id { get; set; } = "";
    public string Nom { get; set; } = "";
    public string Courriel { get; set; } = "";
}

public static class PortalEndpoints
{
    /// <summary>En-tête exigé sur toute écriture : un site tiers ne peut pas l'ajouter sans préalable CORS (défense en profondeur avec SameSite=Strict).</summary>
    public const string HeaderWidget = "X-Requested-With";
    public const string ValeurHeaderWidget = "creno-widget";

    public sealed record LoginRequest(string? ClientId);

    /// <summary>Le navigateur n'envoie QUE ceci : l'identité du client (référence, nom, courriel) est ajoutée côté serveur.</summary>
    public sealed record ReserverRequest(string? EquipeCode, string? ProfilCode, string? BureauCode, DateTimeOffset? DebutUtc, string? Mode = null);

    public static IEndpointRouteBuilder MapPortalEndpoints(this IEndpointRouteBuilder app, bool demoActive)
    {
        if (demoActive) MapDemoSession(app);

        var creno = app.MapGroup("/creno").RequireAuthorization();
        creno.AddEndpointFilter(async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            var estEcriture = !HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method);
            if (estEcriture && http.Request.Headers[HeaderWidget] != ValeurHeaderWidget)
                return Probleme(HttpStatusCode.Forbidden, "Requête refusée", $"L'en-tête {HeaderWidget} est obligatoire.");
            return await next(ctx);
        });

        creno.MapGet("/disponibilites", async (
            string? equipeCode, string? profilCode, string? bureauCode, string? debut, string? fin, string? mode,
            IOptions<CrenoOptions> options, CrenoApiClient api, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(debut) || string.IsNullOrWhiteSpace(fin))
                return Probleme(HttpStatusCode.BadRequest, "Requête invalide", "Les paramètres debut et fin sont obligatoires.");
            if (!options.Value.EstAutorise(equipeCode, profilCode, bureauCode))
                return Probleme(HttpStatusCode.Forbidden, "Accès refusé", "Cette combinaison équipe / profil / bureau n'est pas offerte par ce portail.");

            return Relayer(await api.GetDisponibilitesAsync(equipeCode!, profilCode!, bureauCode!, debut, fin, mode, ct));
        });

        creno.MapPost("/reservations", async (
            ReserverRequest request, ClaimsPrincipal client, IOptions<CrenoOptions> options, CrenoApiClient api, CancellationToken ct) =>
        {
            if (request.DebutUtc is null)
                return Probleme(HttpStatusCode.BadRequest, "Requête invalide", "debutUtc est obligatoire.");
            if (!options.Value.EstAutorise(request.EquipeCode, request.ProfilCode, request.BureauCode))
                return Probleme(HttpStatusCode.Forbidden, "Accès refusé", "Cette combinaison équipe / profil / bureau n'est pas offerte par ce portail.");

            // L'identité vient de la session serveur, jamais du corps de la requête.
            var reponse = await api.CreerReservationAsync(new
            {
                request.EquipeCode,
                request.ProfilCode,
                request.BureauCode,
                request.DebutUtc,
                request.Mode,
                ClientReferenceExterne = client.FindFirstValue(ClaimTypes.NameIdentifier),
                ClientNom = client.FindFirstValue(ClaimTypes.Name),
                ClientCourriel = client.FindFirstValue(ClaimTypes.Email),
            }, ct);

            // Le navigateur n'a pas besoin de l'identifiant d'événement Outlook.
            if (reponse.IsSuccess && reponse.Json() is JsonObject json)
            {
                json.Remove("graphEventId");
                return Results.Content(json.ToJsonString(), "application/json", Encoding.UTF8, reponse.Status);
            }
            return Relayer(reponse);
        });

        creno.MapDelete("/reservations/{id:guid}", async (Guid id, ClaimsPrincipal client, CrenoApiClient api, CancellationToken ct) =>
            // Un client ne peut annuler que ses propres rendez-vous : la référence est imposée par la session.
            Relayer(await api.AnnulerReservationAsync(id, client.FindFirstValue(ClaimTypes.NameIdentifier)!, ct)));

        return app;
    }

    private static void MapDemoSession(IEndpointRouteBuilder app)
    {
        var demo = app.MapGroup("");

        demo.MapGet("/session", (ClaimsPrincipal user) => Results.Ok(new
        {
            authentifie = user.Identity?.IsAuthenticated == true,
            client = user.Identity?.IsAuthenticated == true
                ? new { id = user.FindFirstValue(ClaimTypes.NameIdentifier), nom = user.FindFirstValue(ClaimTypes.Name) }
                : null,
        }));

        demo.MapGet("/demo/clients", (IOptions<DemoOptions> options) =>
            Results.Ok(options.Value.Clients.Select(c => new { c.Id, c.Nom })));

        demo.MapPost("/demo/login", async (LoginRequest request, HttpContext http, IOptions<DemoOptions> options) =>
        {
            var client = options.Value.Clients.FirstOrDefault(c => c.Id == request.ClientId);
            if (client is null) return Probleme(HttpStatusCode.NotFound, "Client introuvable", "Ce client de démonstration n'existe pas.");

            var identity = new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, client.Id), new Claim(ClaimTypes.Name, client.Nom), new Claim(ClaimTypes.Email, client.Courriel)],
                CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignInAsync(new ClaimsPrincipal(identity));
            return Results.Ok(new { id = client.Id, nom = client.Nom });
        });

        demo.MapPost("/demo/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync();
            return Results.NoContent();
        });
    }

    /// <summary>
    /// Relaye la réponse de Creno.Api. Les erreurs 4xx métier (ex. 409 créneau pris) passent telles quelles ;
    /// les erreurs serveur ou d'authentification de l'API sont masquées : le navigateur n'a pas à connaître les détails internes.
    /// </summary>
    private static IResult Relayer(UpstreamResponse r)
    {
        if (r.Status is 401 or 403 or >= 500)
        {
            var status = r.Status == 503 ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.BadGateway;
            return Probleme(status, "Réservation impossible", "Le service de réservation a rencontré un problème. Veuillez réessayer dans un moment.");
        }
        return Results.Content(r.Body, r.ContentType, Encoding.UTF8, r.Status);
    }

    private static IResult Probleme(HttpStatusCode status, string title, string detail)
        => Results.Problem(statusCode: (int)status, title: title, detail: detail);
}
