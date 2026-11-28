namespace Creno.Api.Common.Scheduling;

/// <param name="Actif">Bureau actif ET configuré actif pour l'équipe.</param>
public sealed record OfficeInfo(
    int BureauId, string Code, string Nom, TimeZoneInfo TimeZone,
    TimeOnly Ouverture, TimeOnly Fermeture, bool Actif, int CapaciteMaxJour, int SeuilDebordementPct);

public sealed record AgentInfo(int AgentId, int BureauId, string Email, int Priorite);

public sealed record ProfileInfo(int DureeMinutes, int BufferAvantMinutes, int BufferApresMinutes);

/// <param name="Offices">Bureaux candidats dans l'ordre : d'abord le bureau demandé, puis les bureaux de débordement par <c>Ordre</c>.</param>
/// <param name="Agents">Agents éligibles (actifs, liés au profil, dans un bureau candidat).</param>
/// <param name="BusyByAgent">Plages occupées par agent (Graph + rendez-vous SQL). Un agent absent est considéré libre.</param>
/// <param name="ConfirmedCount">Rendez-vous confirmés de l'équipe pour (bureau assigné, jour local).</param>
/// <param name="Range">Plage dans laquelle le rendez-vous doit tenir entièrement.</param>
/// <param name="EstFerme">Jours où les bureaux sont fermés même s'ils tombent un jour ouvrable (jours fériés) ; <c>null</c> : aucun.</param>
public sealed record PlanInput(
    IReadOnlyList<OfficeInfo> Offices,
    IReadOnlyList<AgentInfo> Agents,
    IReadOnlyDictionary<int, IReadOnlyList<TimeRange>> BusyByAgent,
    Func<int, DateOnly, int> ConfirmedCount,
    ProfileInfo Profile,
    TimeRange Range,
    DateTimeOffset NotBeforeUtc,
    int GranularityMinutes,
    IReadOnlySet<DayOfWeek> OpenDays,
    Func<DateOnly, bool>? EstFerme = null);

/// <param name="Range">Plage du rendez-vous lui-même (sans les buffers).</param>
/// <param name="EstDebordement">Vrai si le bureau retenu n'est pas le bureau demandé.</param>
/// <param name="FreeAgents">Agents libres pour ce créneau (buffers inclus), dans le bureau retenu.</param>
public sealed record PlannedSlot(TimeRange Range, OfficeInfo Office, bool EstDebordement, IReadOnlyList<AgentInfo> FreeAgents);

/// <summary>
/// Moteur de créneaux : croise heures d'ouverture (fuseau du bureau), buffers du profil, disponibilité des agents
/// et règles de charge / débordement. Fonction pure, sans accès base ni Graph.
/// </summary>
public static class SlotPlanner
{
    public static IReadOnlyList<PlannedSlot> Plan(PlanInput input)
    {
        var duree = TimeSpan.FromMinutes(input.Profile.DureeMinutes);
        var avant = TimeSpan.FromMinutes(input.Profile.BufferAvantMinutes);
        var apres = TimeSpan.FromMinutes(input.Profile.BufferApresMinutes);
        var step = TimeSpan.FromMinutes(input.GranularityMinutes);
        var earliest = input.Range.Start > input.NotBeforeUtc ? input.Range.Start : input.NotBeforeUtc;

        // Premier bureau (dans l'ordre de priorité) qui peut accueillir chaque heure de début.
        var chosen = new SortedDictionary<DateTimeOffset, PlannedSlot>();

        for (var i = 0; i < input.Offices.Count; i++)
        {
            var office = input.Offices[i];
            if (!office.Actif || office.CapaciteMaxJour <= 0) continue;

            var officeAgents = input.Agents.Where(a => a.BureauId == office.BureauId).ToArray();
            if (officeAgents.Length == 0) continue; // « au moins un agent actif lié au profil »

            var lastDay = TimeZones.LocalDay(input.Range.End, office.TimeZone);
            for (var day = TimeZones.LocalDay(input.Range.Start, office.TimeZone); day <= lastDay; day = day.AddDays(1))
            {
                if (!input.OpenDays.Contains(day.DayOfWeek) || input.EstFerme?.Invoke(day) == true) continue;

                // Bureau au seuil de débordement ce jour-là : on passe au bureau suivant.
                var confirmes = input.ConfirmedCount(office.BureauId, day);
                if (LoadCalculator.SeuilAtteint(confirmes, office.CapaciteMaxJour, office.SeuilDebordementPct)) continue;

                var windowStart = TimeZones.LocalToUtc(day, office.Ouverture, office.TimeZone);
                var windowEnd = TimeZones.LocalToUtc(day, office.Fermeture, office.TimeZone);

                for (var start = windowStart; start + duree <= windowEnd; start += step)
                {
                    if (start < earliest) continue;
                    if (start + duree > input.Range.End) break;
                    if (chosen.ContainsKey(start)) continue; // déjà pris par un bureau plus prioritaire

                    var block = new TimeRange(start - avant, start + duree + apres);
                    var free = officeAgents.Where(a => IsFree(input.BusyByAgent, a.AgentId, block)).ToArray();
                    if (free.Length == 0) continue; // « aucun agent éligible n'a de créneau libre »

                    chosen[start] = new PlannedSlot(new TimeRange(start, start + duree), office, EstDebordement: i > 0, free);
                }
            }
        }

        return [.. chosen.Values];
    }

    private static bool IsFree(IReadOnlyDictionary<int, IReadOnlyList<TimeRange>> busyByAgent, int agentId, TimeRange block)
        => !busyByAgent.TryGetValue(agentId, out var busy) || !busy.Any(b => b.Overlaps(block));
}

/// <summary>
/// Charge d'un agent autour d'un créneau, toutes équipes confondues (un agent partagé est compté une seule fois).
/// </summary>
/// <param name="Jour">Rendez-vous du jour local du créneau.</param>
/// <param name="Semaine">Rendez-vous de la semaine locale (lundi -> dimanche) du créneau.</param>
/// <param name="Fenetre">Rendez-vous dans la fenêtre glissante de ±14 jours autour du créneau : l'équité se mesure dans la durée,
/// pas seulement jour par jour (sinon le même agent « ouvre » chaque journée creuse).</param>
/// <param name="DernierAttribue">Moment de la dernière attribution à cet agent (<c>null</c> : jamais servi).</param>
public readonly record struct AgentWorkload(int Jour, int Semaine, int Fenetre, DateTimeOffset? DernierAttribue);

/// <summary>
/// Ordre d'attribution équitable. Le premier agent de la liste reçoit le rendez-vous :
/// 1. le moins de rendez-vous ce jour-là, 2. puis cette semaine, 3. puis dans la fenêtre glissante de ±14 jours,
/// 4. puis le moins récemment servi (rotation : à égalité parfaite, chacun son tour),
/// 5. et seulement ensuite la priorité du profil, puis l'identifiant (ordre stable).
/// </summary>
public static class AgentSelector
{
    public static IReadOnlyList<AgentInfo> Rank(IEnumerable<AgentInfo> freeAgents, Func<int, AgentWorkload> workload)
        => [.. freeAgents
            .Select(a => (Agent: a, Load: workload(a.AgentId)))
            .OrderBy(x => x.Load.Jour)
            .ThenBy(x => x.Load.Semaine)
            .ThenBy(x => x.Load.Fenetre)
            .ThenBy(x => x.Load.DernierAttribue ?? DateTimeOffset.MinValue)
            .ThenBy(x => x.Agent.Priorite)
            .ThenBy(x => x.Agent.AgentId)
            .Select(x => x.Agent)];
}
