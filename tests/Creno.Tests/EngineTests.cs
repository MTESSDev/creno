using Creno.Api.Common.Scheduling;
using MDAT;

namespace Creno.Tests;

/// <summary>Moteur de disponibilités : les cas sont dans <c>Tests/*.md</c> (un fichier par méthode).</summary>
public class EngineTests
{
    /// <summary>Lecture de l'AvailabilityView Graph : plages occupées fusionnées.</summary>
    [Test]
    [MarkdownDataSource("~/Tests/{method}.md")]
    public async Task ParseBusy(string view, string start, int interval, Expected expected)
    {
        _ = await Verify.Assert(() => Task.FromResult(
            AvailabilityView.ParseBusy(view, PlannerScenario.Utc(start), interval)
                .Select(r => $"{r.Start:HH:mm}-{r.End:HH:mm}").ToList()), expected);
    }

    /// <summary>Lecture de l'AvailabilityView Graph : plages libres (« 0 » uniquement).</summary>
    [Test]
    [MarkdownDataSource("~/Tests/{method}.md")]
    public async Task ParseFree(string view, string start, int interval, Expected expected)
    {
        _ = await Verify.Assert(() => Task.FromResult(
            AvailabilityView.ParseFree(view, PlannerScenario.Utc(start), interval)
                .Select(r => $"{r.Start:HH:mm}-{r.End:HH:mm}").ToList()), expected);
    }

    /// <summary>Seuil de débordement : ChargePct &gt;= SeuilDebordementPct.</summary>
    [Test]
    [MarkdownDataSource("~/Tests/{method}.md")]
    public async Task SeuilAtteint(int confirmes, int capacite, int seuil, Expected expected)
    {
        _ = await Verify.Assert(() => Task.FromResult(LoadCalculator.SeuilAtteint(confirmes, capacite, seuil).ToString().ToLowerInvariant()), expected);
    }

    /// <summary>Créneaux proposés : heures d'ouverture, buffers, agents occupés, charge et débordement.</summary>
    [Test]
    [MarkdownDataSource("~/Tests/{method}.md")]
    public async Task Plan(PlannerScenario scenario, Expected expected)
    {
        _ = await Verify.Assert(() => Task.FromResult(
            SlotPlanner.Plan(scenario.ToInput()).Select(PlannerScenario.Describe).ToList()), expected);
    }

    /// <summary>Jours fériés et chômés de la fonction publique québécoise (13 par année, dates calculées : Pâques, lundis).</summary>
    [Test]
    [MarkdownDataSource("~/Tests/{method}.md")]
    public async Task JoursFeries(int annee, Expected expected)
    {
        _ = await Verify.Assert(() => Task.FromResult(
            JoursFeriesQuebec.Annee(annee).Select(f => $"{f.Date:yyyy-MM-dd} {f.Nom}").ToList()), expected);
    }

    /// <summary>Un jour donné est-il férié (report des fins de semaine compris) ? Cas tirés de la liste officielle de la convention collective.</summary>
    [Test]
    [MarkdownDataSource("~/Tests/{method}.md")]
    public async Task EstJourFerie(string jour, Expected expected)
    {
        _ = await Verify.Assert(() => Task.FromResult(
            JoursFeriesQuebec.Est(DateOnly.ParseExact(jour, "yyyy-MM-dd")).ToString().ToLowerInvariant()), expected);
    }

    /// <summary>Import d'agents : lecture d'une liste brute de courriels collée (« ; », lignes, champ « À » d'Outlook).</summary>
    [Test]
    [MarkdownDataSource("~/Tests/{method}.md")]
    public async Task ExtraireCourriels(string liste, Expected expected)
    {
        _ = await Verify.Assert(() => Task.FromResult(ListeCourriels.Extraire(liste)), expected);
    }

    /// <summary>Attribution : l'agent libre ayant le moins de rendez-vous confirmés (jour, semaine), puis la priorité.</summary>
    [Test]
    [MarkdownDataSource("~/Tests/{method}.md")]
    public async Task RankAgents(List<AgentDto> agents, Dictionary<int, WorkloadDto> workload, Expected expected)
    {
        _ = await Verify.Assert(() => Task.FromResult(
            AgentSelector.Rank(
                agents.Select(a => new AgentInfo(a.Id, a.Office, $"agent{a.Id}@creno.example", a.Priorite)),
                id => workload.TryGetValue(id, out var w)
                    ? new AgentWorkload(w.Jour, w.Semaine, w.Fenetre, w.Dernier is null ? null : PlannerScenario.Utc(w.Dernier))
                    : new AgentWorkload(0, 0, 0, null))
            .Select(a => a.AgentId).ToList()), expected);
    }
}

public sealed class WorkloadDto
{
    public int Jour { get; set; }
    public int Semaine { get; set; }
    public int Fenetre { get; set; }
    /// <summary>Dernière attribution (ISO 8601 UTC) ; absente : l'agent n'a jamais été servi.</summary>
    public string? Dernier { get; set; }
}
