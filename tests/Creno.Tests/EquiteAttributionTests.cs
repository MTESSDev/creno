using Creno.Api.Common.Scheduling;

namespace Creno.Tests;

/// <summary>
/// Équité de l'attribution : simule des mois de réservations avec le VRAI classement (<see cref="AgentSelector"/>)
/// et vérifie que personne n'est systématiquement favorisé, y compris quand il y a peu de rendez-vous par jour
/// (là où un simple « moins chargé ce jour-là, puis id » donnait toujours le premier de la journée au même agent).
/// </summary>
public class EquiteAttributionTests
{
    private sealed record Attribution(int AgentId, DateOnly Jour, DateTimeOffset Moment);

    /// <summary>Réserve <paramref name="rdvParJour"/> rendez-vous chaque jour ouvrable ; tous les agents sont toujours libres.</summary>
    private static Dictionary<int, int> Simuler(int nbAgents, int rdvParJour, int joursOuvrables, Func<int, int>? priorite = null)
    {
        var agents = Enumerable.Range(1, nbAgents).Select(i => new AgentInfo(i, 1, $"a{i}@creno.example", priorite?.Invoke(i) ?? 100)).ToList();
        var historique = new List<Attribution>();
        var jour = new DateOnly(2026, 1, 5); // lundi
        var horloge = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        for (var fait = 0; fait < joursOuvrables; jour = jour.AddDays(1))
        {
            if (jour.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            fait++;
            var lundi = TimeZones.StartOfWeek(jour);

            for (var n = 0; n < rdvParJour; n++)
            {
                AgentWorkload Charge(int agentId)
                {
                    var siens = historique.Where(h => h.AgentId == agentId).ToList();
                    return new AgentWorkload(
                        Jour: siens.Count(h => h.Jour == jour),
                        Semaine: siens.Count(h => h.Jour >= lundi && h.Jour < lundi.AddDays(7)),
                        Fenetre: siens.Count(h => Math.Abs(h.Jour.DayNumber - jour.DayNumber) <= AvailabilityService.FenetreEquiteJours),
                        DernierAttribue: siens.Count == 0 ? null : siens.Max(h => h.Moment));
                }

                var choisi = AgentSelector.Rank(agents, Charge)[0];
                horloge = horloge.AddMinutes(7); // chaque réservation arrive à un moment distinct
                historique.Add(new Attribution(choisi.AgentId, jour, horloge));
            }
        }
        return agents.ToDictionary(a => a.AgentId, a => historique.Count(h => h.AgentId == a.AgentId));
    }

    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(5)]
    public async Task La_repartition_reste_equitable_quel_que_soit_le_volume_par_jour(int rdvParJour)
    {
        var parts = Simuler(nbAgents: 4, rdvParJour, joursOuvrables: 120);

        // Écart maximal entre l'agent le plus et le moins servi : au plus 2 rendez-vous sur ~120 à 600.
        await Assert.That(parts.Values.Max() - parts.Values.Min()).IsLessThanOrEqualTo(2);
    }

    [Test]
    public async Task Un_seul_rendez_vous_par_jour_ne_favorise_pas_le_premier_agent()
    {
        // Avant la rotation : l'agent 1 ouvrait chaque journée (égalité à zéro) et recevait ~41 % des rendez-vous.
        var parts = Simuler(nbAgents: 4, rdvParJour: 1, joursOuvrables: 240);
        var total = parts.Values.Sum();

        await Assert.That(parts[1] / (double)total).IsLessThan(0.27);
        await Assert.That(parts.Values.Min() / (double)total).IsGreaterThan(0.23);
    }

    [Test]
    public async Task La_priorite_ne_cree_pas_de_favori_a_charge_egale()
    {
        // L'agent 1 a la meilleure priorité (1) mais ne reçoit pas plus de rendez-vous que les autres (100).
        var parts = Simuler(nbAgents: 3, rdvParJour: 2, joursOuvrables: 120, priorite: i => i == 1 ? 1 : 100);

        await Assert.That(parts.Values.Max() - parts.Values.Min()).IsLessThanOrEqualTo(2);
    }
}
