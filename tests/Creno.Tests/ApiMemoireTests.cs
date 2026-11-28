using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Creno.Api.Common.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Creno.Tests;

/// <summary>
/// Essais d'intégration de bout en bout de Creno.Api en mode « données en mémoire » (aucun serveur SQL) :
/// authentification par clé API, administration désactivée, disponibilités avec débordement, réservation, annulation,
/// concurrence sur un même créneau et équité de l'attribution. Chaque test a sa propre base.
/// </summary>
public class ApiMemoireTests
{
    private const string Cle = "cle-de-test-0123456789-abcdefghij";

    private static WebApplicationFactory<Program> Creer()
    {
        // Variables d'environnement : priorité sur appsettings.json, quel que soit le mode d'hébergement de test.
        var nom = $"creno-test-{Guid.NewGuid():N}";
        return new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production"); // le mode Dev d'authentification est interdit hors développement : on teste la vraie configuration
            // UseSetting : appliqué à la création de l'hôte, donc visible des lectures de configuration faites dès le début de Program.cs.
            b.UseSetting("Database:Provider", "Memory");
            b.UseSetting("Database:Name", nom);
            b.UseSetting("Auth:Mode", "ApiKey");
            b.UseSetting("Auth:ApiKeys:0:Name", "test");
            b.UseSetting("Auth:ApiKeys:0:Key", Cle);
            b.UseSetting("Graph:UseFake", "true");
            b.UseSetting("Graph:Fake:BlocsOccupesSimules", "false"); // agents libres : résultats déterministes
        });
    }

    private static HttpClient Client(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", Cle);
        return client;
    }

    private static string Dispos(string profil = "OE", string bureau = "001", int jours = 10)
        => $"/api/disponibilites?equipeCode=EQUIPE_A&profilCode={profil}&bureauCode={bureau}&debut={DateTime.UtcNow:yyyy-MM-ddTHH:mm:ss}Z&fin={DateTime.UtcNow.AddDays(jours):yyyy-MM-ddTHH:mm:ss}Z";

    private static object Reservation(string debutUtc, string client = "CLI-T1", string profil = "OE", string bureau = "001") => new
    {
        equipeCode = "EQUIPE_A", profilCode = profil, bureauCode = bureau, debutUtc,
        clientReferenceExterne = client, clientNom = "Client Test", clientCourriel = "test@exemple.test",
    };

    [Test]
    public async Task Sans_cle_api_les_routes_de_reservation_sont_refusees()
    {
        using var factory = Creer();
        var anonyme = factory.CreateClient();

        var reponse = await anonyme.GetAsync(Dispos());

        await Assert.That(reponse.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Ladministration_est_desactivee_meme_avec_une_cle_valide_ou_un_en_tete_dev()
    {
        using var factory = Creer();
        var client = Client(factory);
        client.DefaultRequestHeaders.Add("X-Dev-User", "gestionnaire.a@creno.example"); // ignoré hors mode Dev

        var equipes = await client.GetAsync("/api/admin/equipes");
        var profils = await client.GetAsync("/api/admin/equipes/1/profils");
        var agents = await client.GetAsync("/api/admin/agents");

        foreach (var r in new[] { equipes, profils, agents })
            await Assert.That(r.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized).IsTrue();
    }

    [Test]
    public async Task Le_demarrage_est_refuse_sans_cle_api_solide()
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            b.UseSetting("Database:Provider", "Memory");
            b.UseSetting("Database:Name", $"x-{Guid.NewGuid():N}");
            b.UseSetting("Auth:Mode", "ApiKey");
            b.UseSetting("Auth:ApiKeys:0:Name", "faible");
            b.UseSetting("Auth:ApiKeys:0:Key", "123");
            b.UseSetting("Graph:UseFake", "true");
        });

        InvalidOperationException? erreur = null;
        try { factory.CreateClient(); } catch (InvalidOperationException e) { erreur = e; }
        factory.Dispose();

        await Assert.That(erreur).IsNotNull();
        await Assert.That(erreur!.Message.Contains("Auth:ApiKeys")).IsTrue();
    }

    [Test]
    public async Task Les_donnees_de_demonstration_produisent_un_debordement_vers_un_bureau_voisin()
    {
        using var factory = Creer();
        var client = Client(factory);

        // Au prochain jour ouvrable, le bureau 001 est à 7/8 (seuil de 85 %) : ses créneaux passent par le bureau 342 ou 215.
        var reponse = await client.GetFromJsonAsync<JsonNode>(Dispos());
        var creneaux = reponse!["creneaux"]!.AsArray();

        await Assert.That(creneaux.Count).IsGreaterThan(0);
        await Assert.That(creneaux.Any(c => c!["estDebordement"]!.GetValue<bool>())).IsTrue();
        await Assert.That((string?)reponse["bureauDemande"]!["code"]).IsEqualTo("001");
    }

    [Test]
    public async Task Une_reservation_est_confirmee_puis_annulee_et_le_creneau_se_libere()
    {
        using var factory = Creer();
        var client = Client(factory);
        var avant = await client.GetFromJsonAsync<JsonNode>(Dispos());
        var debut = (string)avant!["creneaux"]![0]!["debutUtc"]!;

        var creation = await client.PostAsJsonAsync("/api/reservations", Reservation(debut));
        var corps = await creation.Content.ReadFromJsonAsync<JsonNode>();
        await Assert.That(creation.StatusCode).IsEqualTo(HttpStatusCode.Created);
        await Assert.That((string?)corps!["statut"]).IsEqualTo("Confirme");
        await Assert.That(((string?)corps["teamsJoinUrl"])?.StartsWith("https://") ?? false).IsTrue();
        var id = (string)corps["bookingId"]!;

        // La mauvaise référence client ne peut pas annuler ; la bonne oui ; l'opération est idempotente.
        var autreClient = await client.DeleteAsync($"/api/reservations/{id}?clientReferenceExterne=AUTRE");
        var annulation = await client.DeleteAsync($"/api/reservations/{id}?clientReferenceExterne=CLI-T1");
        var encore = await client.DeleteAsync($"/api/reservations/{id}?clientReferenceExterne=CLI-T1");
        await Assert.That(autreClient.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That(annulation.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        await Assert.That(encore.StatusCode).IsEqualTo(HttpStatusCode.NoContent);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CrenoDbContext>();
        await Assert.That((await db.RendezVous.FirstAsync(r => r.Id == Guid.Parse(id))).Statut).IsEqualTo(StatutRendezVous.Annule);
    }

    [Test]
    public async Task Des_reservations_simultanees_sur_un_meme_creneau_ne_chevauchent_jamais_un_agent()
    {
        using var factory = Creer();
        var client = Client(factory);
        var avant = await client.GetFromJsonAsync<JsonNode>(Dispos());
        var debut = (string)avant!["creneaux"]![0]!["debutUtc"]!;

        var reponses = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(i => client.PostAsJsonAsync("/api/reservations", Reservation(debut, $"CLI-P{i}"))));

        var succes = reponses.Count(r => r.StatusCode == HttpStatusCode.Created);
        await Assert.That(succes).IsGreaterThan(0);
        await Assert.That(reponses.All(r => r.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict)).IsTrue();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CrenoDbContext>();
        var actifs = await db.RendezVous.Where(r => r.Statut != StatutRendezVous.Annule).ToListAsync();
        foreach (var groupe in actifs.GroupBy(r => r.AgentId))
        {
            var liste = groupe.OrderBy(r => r.DebutUtc).ToList();
            for (var i = 1; i < liste.Count; i++)
                await Assert.That(liste[i].DebutUtc >= liste[i - 1].FinUtc).IsTrue(); // aucun chevauchement pour un même agent
        }
        await Assert.That(actifs.Count(r => r.ClientReferenceExterne.StartsWith("CLI-P"))).IsEqualTo(succes);
    }

    [Test]
    public async Task Un_rendez_vous_par_jour_sur_plusieurs_jours_alterne_entre_les_agents()
    {
        using var factory = Creer();
        var client = Client(factory);

        // Un rendez-vous par jour à la même heure, au bureau 342 (2 agents pour le profil OE) : l'ancien classement donnait tout au même agent.
        var dispos = await client.GetFromJsonAsync<JsonNode>(Dispos(bureau: "342", jours: 21));
        var parJour = dispos!["creneaux"]!.AsArray()
            .GroupBy(c => ((string)c!["debutUtc"]!)[..10])
            .Select(g => (string)g.First(c => !c!["estDebordement"]!.GetValue<bool>())!["debutUtc"]!)
            .Take(8).ToList();
        await Assert.That(parJour.Count).IsEqualTo(8);

        foreach (var (debut, i) in parJour.Select((d, i) => (d, i)))
        {
            var r = await client.PostAsJsonAsync("/api/reservations", Reservation(debut, $"CLI-E{i}", bureau: "342"));
            await Assert.That(r.StatusCode).IsEqualTo(HttpStatusCode.Created);
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CrenoDbContext>();
        var parAgent = (await db.RendezVous.Where(r => r.ClientReferenceExterne.StartsWith("CLI-E")).ToListAsync())
            .GroupBy(r => r.AgentId).Select(g => g.Count()).ToList();

        await Assert.That(parAgent.Count).IsGreaterThanOrEqualTo(2);              // plusieurs agents servis
        await Assert.That(parAgent.Max() - parAgent.Min()).IsLessThanOrEqualTo(1); // répartition équitable
    }
}
