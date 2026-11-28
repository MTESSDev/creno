using Creno.Api.Common.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Common.Data;

/// <summary>
/// Mode « données en mémoire » (<c>Database:Provider=Memory</c>) : charge au démarrage le même jeu de démonstration que
/// <c>database/002_seed.sql</c> (2 équipes, 3 bureaux, 6 profils, 8 agents dont 3 partagés, et des rendez-vous le prochain jour ouvrable
/// pour que le débordement soit visible). Les données vivent dans le processus : elles repartent de zéro à chaque redémarrage.
/// </summary>
public sealed class DemoDataSeeder(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DemoDataSeeder> logger) : IHostedService
{
    private static readonly TimeZoneInfo Montreal = TimeZones.Find("America/Toronto");

    public async Task StartAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CrenoDbContext>();
        if (await db.Equipes.AnyAsync(ct)) return;

        // ── Équipes, bureaux, profils, agents ──
        var eqA = new Equipe { Code = "EQUIPE_A", Nom = "Équipe A — Services d'emploi", LigneAffaires = "Emploi et main-d'œuvre" };
        var eqB = new Equipe { Code = "EQUIPE_B", Nom = "Équipe B — Aide financière", LigneAffaires = "Solidarité sociale" };
        db.Equipes.AddRange(eqA, eqB);

        var b001 = new Bureau { Code = "001", Nom = "BSQ 001", FuseauHoraire = "America/Toronto", HeureOuverture = new TimeOnly(8, 30), HeureFermeture = new TimeOnly(16, 30) };
        var b342 = new Bureau { Code = "342", Nom = "BSQ 342", FuseauHoraire = "America/Toronto", HeureOuverture = new TimeOnly(8, 30), HeureFermeture = new TimeOnly(16, 30) };
        var b215 = new Bureau { Code = "215", Nom = "BSQ 215", FuseauHoraire = "America/Halifax", HeureOuverture = new TimeOnly(8, 30), HeureFermeture = new TimeOnly(16, 30) }; // Îles-de-la-Madeleine
        db.Bureaux.AddRange(b001, b342, b215);
        await db.SaveChangesAsync(ct); // génère les identifiants des équipes et des bureaux

        Profil P(Equipe e, string code, string nom, int duree, int avant, int apres) =>
            new() { EquipeId = e.Id, Code = code, Nom = nom, DureeMinutes = duree, BufferAvantMinutes = avant, BufferApresMinutes = apres };
        var oe = P(eqA, "OE", "Objectif emploi", 60, 5, 10);
        var suivi = P(eqA, "SUIVI_30", "Suivi de 30 minutes", 30, 0, 5);
        var orien = P(eqA, "ORIENTATION", "Orientation professionnelle", 45, 5, 5);
        var demande = P(eqB, "DEMANDE_AIDE", "Demande d'aide financière", 60, 10, 10);
        var revision = P(eqB, "REVISION_DOSSIER", "Révision de dossier", 30, 0, 10);
        var info = P(eqB, "INFO_GENERALE", "Information générale", 20, 0, 0);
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

        AgentProfil L(Agent a, Profil p, int priorite) => new() { AgentId = a.Id, ProfilId = p.Id, Priorite = priorite };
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
        while (jour.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) jour = jour.AddDays(1);

        var n = 0;
        RendezVous R(Equipe e, Profil p, Agent a, int heure, int minute, int duree)
        {
            n++;
            var debut = TimeZones.LocalToUtc(jour, new TimeOnly(heure, minute), Montreal);
            return new RendezVous
            {
                Id = Guid.NewGuid(), EquipeId = e.Id, ProfilId = p.Id, BureauDemandeId = b001.Id, BureauAssigneId = b001.Id, AgentId = a.Id,
                EstDebordement = false, DebutUtc = debut, FinUtc = debut.AddMinutes(duree),
                ClientReferenceExterne = $"DEMO-{n}", ClientNom = $"Client démo {n}", ClientCourriel = $"client{n}@exemple.test",
                Statut = StatutRendezVous.Confirme, GraphEventId = $"seed-event-{n}", TeamsJoinUrl = "https://teams.fake.creno.example/join/seed",
                DateCreationUtc = clock.GetUtcNow().AddMinutes(-60 + n), // ordre d'attribution stable pour la rotation
            };
        }
        db.RendezVous.AddRange(
            // Équipe A / bureau 001 : 7 rendez-vous confirmés sur une capacité de 8 (87,5 % >= seuil de 85 %) : le débordement est visible.
            R(eqA, oe, alice, 9, 0, 60), R(eqA, oe, alice, 10, 30, 60), R(eqA, oe, alice, 13, 30, 60),
            R(eqA, oe, benoit, 9, 0, 60), R(eqA, orien, benoit, 11, 0, 45), R(eqA, orien, benoit, 14, 0, 45),
            R(eqA, suivi, chantal, 10, 0, 30),
            // Équipe B : Chantal est partagée, son créneau de 14 h est donc aussi bloqué côté équipe A.
            R(eqB, demande, chantal, 14, 0, 60));
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Données de démonstration chargées en mémoire (jour des rendez-vous de démo : {Jour}).", jour);
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
