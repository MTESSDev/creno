extern alias Bff;

using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Bff::Creno.DemoPortalBff;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Creno.Tests;

/// <summary>
/// Propriétés de sécurité du BFF du portail : le navigateur (donc le widget) ne peut ni choisir l'identité du client,
/// ni voir la clé API, ni réserver une combinaison non autorisée. Creno.Api est remplacé par un faux serveur.
/// </summary>
public class PortalBffTests
{
    private sealed record Appel(HttpMethod Method, string PathAndQuery, string? Body, string? ApiKey);

    private sealed class FauxCrenoApi(Func<HttpRequestMessage, HttpResponseMessage> repondre) : HttpMessageHandler
    {
        public List<Appel> Appels { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            Appels.Add(new Appel(request.Method, request.RequestUri!.PathAndQuery, body,
                request.Headers.TryGetValues("X-Api-Key", out var v) ? v.FirstOrDefault() : null));
            return repondre(request);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static (HttpClient Client, FauxCrenoApi Api, WebApplicationFactory<Bff::Program> Factory) Creer(Func<HttpRequestMessage, HttpResponseMessage> repondre)
    {
        var api = new FauxCrenoApi(repondre);
        var factory = new WebApplicationFactory<Bff::Program>().WithWebHostBuilder(b => b.ConfigureServices(services =>
            services.AddHttpClient<CrenoApiClient>().ConfigurePrimaryHttpMessageHandler(() => api)));
        return (factory.CreateClient(), api, factory);
    }

    private static HttpRequestMessage Requete(HttpMethod method, string url, object? body = null, bool headerWidget = true)
    {
        var r = new HttpRequestMessage(method, url);
        if (body is not null) r.Content = JsonContent.Create(body);
        if (headerWidget) r.Headers.Add("X-Requested-With", "creno-widget");
        return r;
    }

    private static async Task Connecter(HttpClient client, string clientId = "CLI-1001")
    {
        var r = await client.SendAsync(Requete(HttpMethod.Post, "/portal-bff/demo/login", new { clientId }));
        r.EnsureSuccessStatusCode();
    }

    private const string ReservationAmont = """
        {"bookingId":"11111111-1111-1111-1111-111111111111","statut":"Confirme","equipeCode":"EQUIPE_A","profilCode":"OE",
         "debutUtc":"2026-12-01T14:00:00+00:00","finUtc":"2026-12-01T15:00:00+00:00",
         "bureauDemande":{"id":1,"code":"001","nom":"BSQ 001","fuseauHoraire":"America/Toronto"},
         "bureauAssigne":{"id":1,"code":"001","nom":"BSQ 001","fuseauHoraire":"America/Toronto"},
         "estDebordement":false,"teamsJoinUrl":"https://teams.example/join/1","graphEventId":"AAMk-secret-event-id"}
        """;

    private static readonly object CorpsReservation = new
    {
        equipeCode = "EQUIPE_A", profilCode = "OE", bureauCode = "001", debutUtc = "2026-12-01T14:00:00Z",
        // Tentative d'usurpation : ces champs doivent être ignorés.
        clientReferenceExterne = "PIRATE", clientNom = "Pirate", clientCourriel = "pirate@exemple.test",
    };

    [Test]
    public async Task Sans_session_les_appels_creno_sont_refuses()
    {
        var (client, api, factory) = Creer(_ => Json(HttpStatusCode.OK, "{}"));
        using var _ = factory;

        var reponse = await client.GetAsync("/portal-bff/creno/disponibilites?equipeCode=EQUIPE_A&profilCode=OE&bureauCode=001&debut=2026-12-01T00:00:00Z&fin=2026-12-02T00:00:00Z");

        await Assert.That(reponse.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(api.Appels.Count).IsEqualTo(0);
    }

    [Test]
    public async Task La_reservation_utilise_lidentite_de_la_session_et_la_cle_api_du_serveur()
    {
        var (client, api, factory) = Creer(_ => Json(HttpStatusCode.Created, ReservationAmont));
        using var _ = factory;
        await Connecter(client, "CLI-1002");

        var reponse = await client.SendAsync(Requete(HttpMethod.Post, "/portal-bff/creno/reservations", CorpsReservation));

        await Assert.That(reponse.StatusCode).IsEqualTo(HttpStatusCode.Created);
        var envoye = JsonNode.Parse(api.Appels.Single().Body!)!;
        await Assert.That((string?)envoye["clientReferenceExterne"]).IsEqualTo("CLI-1002");
        await Assert.That((string?)envoye["clientNom"]).IsEqualTo("Jean Gagnon");
        await Assert.That((string?)envoye["clientCourriel"]).IsEqualTo("jean.gagnon@exemple.test");
        await Assert.That(api.Appels.Single().ApiKey).IsEqualTo("dev-only-creno-api-key");

        // Le navigateur ne reçoit pas l'identifiant interne de l'événement Outlook.
        var texte = await reponse.Content.ReadAsStringAsync();
        await Assert.That(texte.Contains("graphEventId")).IsFalse();
        await Assert.That(texte.Contains("AAMk-secret-event-id")).IsFalse();
        await Assert.That(texte.Contains("dev-only-creno-api-key")).IsFalse();
    }

    [Test]
    public async Task Une_ecriture_sans_lentete_du_widget_est_refusee()
    {
        var (client, api, factory) = Creer(_ => Json(HttpStatusCode.Created, ReservationAmont));
        using var _ = factory;
        await Connecter(client);

        var reponse = await client.SendAsync(Requete(HttpMethod.Post, "/portal-bff/creno/reservations", CorpsReservation, headerWidget: false));

        await Assert.That(reponse.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(api.Appels.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Une_combinaison_equipe_profil_bureau_non_autorisee_est_refusee()
    {
        var (client, api, factory) = Creer(_ => Json(HttpStatusCode.Created, ReservationAmont));
        using var _ = factory;
        await Connecter(client);

        var autreEquipe = await client.SendAsync(Requete(HttpMethod.Post, "/portal-bff/creno/reservations",
            new { equipeCode = "EQUIPE_B", profilCode = "DEMANDE_AIDE", bureauCode = "001", debutUtc = "2026-12-01T14:00:00Z" }));
        var dispos = await client.GetAsync("/portal-bff/creno/disponibilites?equipeCode=EQUIPE_B&profilCode=INFO_GENERALE&bureauCode=001&debut=2026-12-01T00:00:00Z&fin=2026-12-02T00:00:00Z");

        await Assert.That(autreEquipe.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(dispos.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(api.Appels.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Lannulation_impose_la_reference_du_client_connecte()
    {
        var (client, api, factory) = Creer(_ => new HttpResponseMessage(HttpStatusCode.NoContent));
        using var _ = factory;
        await Connecter(client, "CLI-1003");

        var reponse = await client.SendAsync(Requete(HttpMethod.Delete,
            "/portal-bff/creno/reservations/11111111-1111-1111-1111-111111111111?clientReferenceExterne=CLI-1001"));

        await Assert.That(reponse.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        await Assert.That(api.Appels.Single().PathAndQuery)
            .IsEqualTo("/api/reservations/11111111-1111-1111-1111-111111111111?clientReferenceExterne=CLI-1003");
    }

    [Test]
    public async Task Une_erreur_interne_de_lapi_est_masquee()
    {
        var (client, _, factory) = Creer(_ => Json(HttpStatusCode.BadGateway,
            """{"title":"Microsoft Graph indisponible","detail":"Échec interne secret sur alice.tremblay@creno.example"}"""));
        using var _f = factory;
        await Connecter(client);

        var reponse = await client.SendAsync(Requete(HttpMethod.Post, "/portal-bff/creno/reservations", CorpsReservation));
        var texte = await reponse.Content.ReadAsStringAsync();

        await Assert.That(reponse.StatusCode).IsEqualTo(HttpStatusCode.BadGateway);
        await Assert.That(texte.Contains("secret")).IsFalse();
        await Assert.That(texte.Contains("alice.tremblay")).IsFalse();
    }

    [Test]
    public async Task Un_conflit_metier_409_est_relaye_au_widget()
    {
        var (client, _, factory) = Creer(_ => Json(HttpStatusCode.Conflict,
            """{"title":"Conflit","status":409,"detail":"Ce créneau n'est plus disponible."}"""));
        using var _f = factory;
        await Connecter(client);

        var reponse = await client.SendAsync(Requete(HttpMethod.Post, "/portal-bff/creno/reservations", CorpsReservation));

        await Assert.That(reponse.StatusCode).IsEqualTo(HttpStatusCode.Conflict);
        await Assert.That((await reponse.Content.ReadAsStringAsync()).Contains("n'est plus disponible")).IsTrue();
    }
}
