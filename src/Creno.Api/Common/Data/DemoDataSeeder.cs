using Creno.Api.Common.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Common.Data;

/// <summary>
/// Mode « données en mémoire » (<c>Database:Provider=Memory</c>) : charge au démarrage le même jeu de démonstration que
/// <c>database/002_seed.sql</c> (2 équipes, 3 bureaux avec adresse fictive, 6 profils dont certains en personne, 8 agents dont 3 partagés,
/// et des rendez-vous le prochain jour ouvrable pour que le débordement soit visible), auquel s'ajoutent des rendez-vous répartis sur les
/// semaines suivantes : un calendrier réaliste n'est jamais vide. Les données vivent dans le processus : elles repartent de zéro à chaque redémarrage.
/// </summary>
public sealed class DemoDataSeeder(IServiceScopeFactory scopes, TimeProvider clock, IConfiguration configuration, ILogger<DemoDataSeeder> logger) : IHostedService
{
    private static readonly TimeZoneInfo Montreal = TimeZones.Find("America/Toronto");

    /// <summary>Fin de semaine ou jour férié : aucun rendez-vous de démonstration.</summary>
    private static bool JourFerme(DateOnly jour) => jour.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || JoursFeriesQuebec.Est(jour);

    public async Task StartAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CrenoDbContext>();
        if (await db.Equipes.AnyAsync(ct)) return;

        // ── Équipes, bureaux, profils, agents ──
        var eqA = new Equipe { Code = "EQUIPE_A", Nom = "Équipe A — Services d'emploi", LigneAffaires = "Emploi et main-d'œuvre" };
        var eqB = new Equipe { Code = "EQUIPE_B", Nom = "Équipe B — Aide financière", LigneAffaires = "Solidarité sociale" };
        db.Equipes.AddRange(eqA, eqB);

        var b001 = new Bureau { Code = "001", Nom = "BSQ 001", FuseauHoraire = "America/Toronto", Adresse = "1500, rue Sainte-Catherine Est, bureau 200, Montréal (Québec) H2L 2H4", HeureOuverture = new TimeOnly(8, 30), HeureFermeture = new TimeOnly(16, 30) };
        var b342 = new Bureau { Code = "342", Nom = "BSQ 342", FuseauHoraire = "America/Toronto", Adresse = "6800, boulevard Saint-Laurent, Montréal (Québec) H2S 3C9", HeureOuverture = new TimeOnly(8, 30), HeureFermeture = new TimeOnly(16, 30) };
        var b215 = new Bureau { Code = "215", Nom = "BSQ 215", FuseauHoraire = "America/Halifax", Adresse = "120, chemin du Quai, Cap-aux-Meules, Îles-de-la-Madeleine (Québec) G4T 1B6", HeureOuverture = new TimeOnly(8, 30), HeureFermeture = new TimeOnly(16, 30) }; // Îles-de-la-Madeleine (adresses fictives)
        db.Bureaux.AddRange(b001, b342, b215);
        await db.SaveChangesAsync(ct); // génère les identifiants des équipes et des bureaux

        const ModeRencontre Virtuel = ModeRencontre.Virtuel, EnPersonne = ModeRencontre.EnPersonne, LesDeux = Virtuel | EnPersonne;
        Profil P(Equipe e, string code, string nom, int duree, int avant, int apres, ModeRencontre modes) =>
            new() { EquipeId = e.Id, Code = code, Nom = nom, DureeMinutes = duree, BufferAvantMinutes = avant, BufferApresMinutes = apres, ModesPermis = modes };
        var oe = P(eqA, "OE", "Objectif emploi", 60, 5, 10, LesDeux);
        var suivi = P(eqA, "SUIVI_30", "Suivi de 30 minutes", 30, 0, 5, Virtuel);
        var orien = P(eqA, "ORIENTATION", "Orientation professionnelle", 45, 5, 5, EnPersonne);
        var demande = P(eqB, "DEMANDE_AIDE", "Demande d'aide financière", 60, 10, 10, EnPersonne); // documents originaux à présenter
        var revision = P(eqB, "REVISION_DOSSIER", "Révision de dossier", 30, 0, 10, Virtuel);
        var info = P(eqB, "INFO_GENERALE", "Information générale", 20, 0, 0, LesDeux);
        db.Profils.AddRange(oe, suivi, orien, demande, revision, info);

        Agent A(string courriel, string nom, Bureau b) => new() { EntraUserId = courriel, NomComplet = nom, BureauId = b.Id };
        var alice = A("alice.tremblay@creno.example", "Alice Tremblay", b001);
        var benoit = A("benoit.gagnon@creno.example", "Benoît Gagnon", b001);
        var chantal = A("chantal.roy@creno.example", "Chantal Roy", b001);
        var david = A("david.lavoie@creno.example", "David Lavoie", b342);
        var emilie = A("emilie.bouchard@creno.example", "Émilie Bouchard", b342);
        var francois = A("francois.pelletier@creno.example", "François Pelletier", b342);
        var genevieve = A("genevieve.cote@creno.example", "Geneviève Côté", b215);
        var hugo = A("hugo.fortin@creno.example", "Hugo Fortin", b215);
        db.Agents.AddRange(alice, benoit, chantal, david, emilie, francois, genevieve, hugo);
        await db.SaveChangesAsync(ct); // génère les identifiants des profils et des agents

        // ── Droits du dashboard, capacité, débordement, affectations ──
        db.EquipeMembres.AddRange(
            new EquipeMembre { EquipeId = eqA.Id, EntraUserId = "gestionnaire.a@creno.example", Role = RoleMembre.Gestionnaire },
            new EquipeMembre { EquipeId = eqB.Id, EntraUserId = "gestionnaire.b@creno.example", Role = RoleMembre.Gestionnaire },
            new EquipeMembre { EquipeId = eqA.Id, EntraUserId = "directeur@creno.example", Role = RoleMembre.Gestionnaire },
            new EquipeMembre { EquipeId = eqB.Id, EntraUserId = "directeur@creno.example", Role = RoleMembre.Gestionnaire },
            new EquipeMembre { EquipeId = eqA.Id, EntraUserId = "alice.tremblay@creno.example", Role = RoleMembre.Agent });

        EquipeBureau C(Equipe e, Bureau b, int capacite, int seuil) => new() { EquipeId = e.Id, BureauId = b.Id, CapaciteMaxJour = capacite, SeuilDebordementPct = seuil };
        db.EquipeBureaux.AddRange(C(eqA, b001, 8, 85), C(eqA, b342, 10, 85), C(eqA, b215, 6, 80), C(eqB, b001, 6, 80), C(eqB, b342, 8, 85), C(eqB, b215, 5, 90));

        BureauDebordement D(Equipe e, Bureau source, Bureau cible, int ordre) => new() { EquipeId = e.Id, BureauSourceId = source.Id, BureauCibleId = cible.Id, Ordre = ordre };
        db.BureauDebordements.AddRange(
            D(eqA, b001, b342, 1), D(eqA, b001, b215, 2), D(eqA, b342, b001, 1), D(eqA, b342, b215, 2), D(eqA, b215, b342, 1), D(eqA, b215, b001, 2),
            D(eqB, b001, b215, 1), D(eqB, b001, b342, 2), D(eqB, b342, b215, 1), D(eqB, b342, b001, 2), D(eqB, b215, b001, 1), D(eqB, b215, b342, 2));

        var liens = new List<(Agent Agent, Profil Profil)>();
        AgentProfil L(Agent a, Profil p, int priorite)
        {
            liens.Add((a, p));
            return new() { AgentId = a.Id, ProfilId = p.Id, Priorite = priorite };
        }
        db.AgentProfils.AddRange(
            L(alice, oe, 10), L(alice, suivi, 10),
            L(benoit, oe, 20), L(benoit, orien, 10),
            L(chantal, suivi, 20), L(chantal, demande, 10), L(chantal, info, 10),
            L(david, oe, 10), L(david, orien, 20),
            L(emilie, oe, 30), L(emilie, demande, 10), L(emilie, revision, 10),
            L(francois, revision, 20), L(francois, info, 20),
            L(genevieve, oe, 10), L(genevieve, suivi, 10), L(genevieve, orien, 10),
            L(hugo, suivi, 30), L(hugo, demande, 20), L(hugo, info, 30), L(hugo, revision, 30));

        // ── Rendez-vous de démonstration : prochain jour ouvrable (heure de Montréal) ──
        var jour = TimeZones.LocalDay(clock.GetUtcNow(), Montreal).AddDays(1);
        while (JourFerme(jour)) jour = jour.AddDays(1);

        var n = 0;
        RendezVous Creer(Equipe e, Profil p, Agent a, DateOnly jourLocal, TimeOnly heure, ModeRencontre mode, DateTimeOffset creation)
        {
            n++;
            var debut = TimeZones.LocalToUtc(jourLocal, heure, Montreal);
            return new RendezVous
            {
                Id = Guid.NewGuid(), EquipeId = e.Id, ProfilId = p.Id, BureauDemandeId = a.BureauId, BureauAssigneId = a.BureauId, AgentId = a.Id,
                EstDebordement = false, Mode = mode, DebutUtc = debut, FinUtc = debut.AddMinutes(p.DureeMinutes),
                ClientReferenceExterne = $"DEMO-{n}", ClientNom = $"Client démo {n}", ClientCourriel = $"client{n}@exemple.test",
                Statut = StatutRendezVous.Confirme, GraphEventId = $"seed-event-{n}",
                TeamsJoinUrl = mode == EnPersonne ? null : "https://teams.fake.creno.example/join/seed",
                DateCreationUtc = creation,
            };
        }
        // Un profil à un seul mode impose ce mode ; sinon les rendez-vous de démonstration sont virtuels.
        static ModeRencontre ModeDe(Profil p) => p.ModesPermis == EnPersonne ? EnPersonne : Virtuel;
        // Ordre d'attribution stable pour la rotation : les premiers rendez-vous sont les plus anciens.
        RendezVous R(Equipe e, Profil p, Agent a, int heure, int minute, int duree)
            => Creer(e, p, a, jour, new TimeOnly(heure, minute), ModeDe(p), clock.GetUtcNow().AddMinutes(-60 + n + 1));
        db.RendezVous.AddRange(
            // Équipe A / bureau 001 : 7 rendez-vous confirmés sur une capacité de 8 (87,5 % >= seuil de 85 %) : le débordement est visible.
            R(eqA, oe, alice, 9, 0, 60), R(eqA, oe, alice, 10, 30, 60), R(eqA, oe, alice, 13, 30, 60),
            R(eqA, oe, benoit, 9, 0, 60), R(eqA, orien, benoit, 11, 0, 45), R(eqA, orien, benoit, 14, 0, 45),
            R(eqA, suivi, chantal, 10, 0, 30),
            // Équipe B : Chantal est partagée, son créneau de 14 h est donc aussi bloqué côté équipe A.
            R(eqB, demande, chantal, 14, 0, 60));

        // ── Charge des semaines suivantes : chaque agent a déjà quelques rendez-vous (calendrier réaliste : jamais vide, parfois plein) ──
        var rng = new Random(2026);
        var jourCourant = jour;
        // Database:DemoJoursOuvrables : nombre de jours ouvrables chargés après le premier (14 par défaut ; 0 = aucun, utile aux essais déterministes).
        var joursACharger = configuration.GetValue<int?>("Database:DemoJoursOuvrables") ?? 14;
        for (var i = 0; i < joursACharger; i++)
        {
            do jourCourant = jourCourant.AddDays(1); while (JourFerme(jourCourant));
            foreach (var agent in new[] { alice, benoit, chantal, david, emilie, francois, genevieve, hugo })
            {
                var profils = liens.Where(l => l.Agent == agent).Select(l => l.Profil).ToList();
                var tirage = rng.Next(100);
                var nombre = tirage < 18 ? 0 : tirage < 50 ? 1 : tirage < 82 ? 2 : 3;
                var libreA = new TimeOnly(9, 0);
                for (var k = 0; k < nombre; k++)
                {
                    var profil = profils[rng.Next(profils.Count)];
                    var debut = libreA.AddMinutes(rng.Next(0, 6) * 30);
                    if (debut >= new TimeOnly(11, 30) && debut < new TimeOnly(13, 0)) debut = new TimeOnly(13, 0); // pas pendant le dîner
                    if (debut.AddMinutes(profil.DureeMinutes) > new TimeOnly(16, 30)) break;
                    var equipe = profil.EquipeId == eqA.Id ? eqA : eqB;
                    var mode = profil.ModesPermis == LesDeux ? (rng.Next(100) < 40 ? EnPersonne : Virtuel) : ModeDe(profil);
                    db.RendezVous.Add(Creer(equipe, profil, agent, jourCourant, debut, mode, clock.GetUtcNow().AddDays(-1 - rng.Next(10))));
                    libreA = debut.AddMinutes(profil.DureeMinutes + 30); // l'agent n'est pas à deux endroits à la fois
                }
            }
        }
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Données de démonstration chargées en mémoire (jour des rendez-vous de démo : {Jour}).", jour);
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
