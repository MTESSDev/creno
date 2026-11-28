using Creno.Api.Common.Data;
using Creno.Api.Common.Graph;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Creno.Api.Common.Scheduling;

public sealed record BookingPlan(Equipe Equipe, Profil Profil, Bureau BureauDemande, ModeRencontre Mode, IReadOnlyList<PlannedSlot> Slots);

/// <summary>
/// Orchestre le calcul de disponibilités : charge les règles en base, interroge Graph en lot,
/// fusionne les rendez-vous SQL (dont ceux « En cours », pas encore dans Outlook) puis délègue à <see cref="SlotPlanner"/>.
/// Partagé par la recherche de disponibilités et la réservation, pour que les deux appliquent exactement les mêmes règles.
/// </summary>
public sealed class AvailabilityService(
    CrenoDbContext db,
    IGraphBookingService graph,
    IOptions<BookingOptions> options,
    TimeProvider clock)
{
    /// <summary>Demi-largeur (en jours) de la fenêtre glissante qui sert à mesurer l'équité dans la durée.</summary>
    public const int FenetreEquiteJours = 14;

    private readonly BookingOptions _options = options.Value;

    /// <summary>
    /// Créneaux proposés dans [debut, fin) pour le profil, en partant du bureau demandé.
    /// <paramref name="mode"/> : mode choisi par le client (<c>null</c> = celui par défaut du profil). Une rencontre en personne n'a lieu
    /// qu'au bureau demandé : aucun débordement vers un bureau voisin (le client ne se déplacera pas dans une autre ville).
    /// </summary>
    public Task<BookingPlan> PlanAsync(
        string equipeCode, string profilCode, string bureauCode, TimeRange range,
        ModeRencontre? mode = null, IReadOnlySet<int>? excludedAgentIds = null, CancellationToken ct = default)
        => PlanCoreAsync(equipeCode, profilCode, bureauCode, _ => range, mode, excludedAgentIds, ct);

    /// <summary>Planifie un seul créneau commençant exactement à <paramref name="start"/> (durée du profil).</summary>
    public Task<BookingPlan> PlanSlotAsync(
        string equipeCode, string profilCode, string bureauCode, DateTimeOffset start,
        ModeRencontre? mode = null, IReadOnlySet<int>? excludedAgentIds = null, CancellationToken ct = default)
        => PlanCoreAsync(equipeCode, profilCode, bureauCode, p => new TimeRange(start, start.AddMinutes(p.DureeMinutes)), mode, excludedAgentIds, ct);

    private async Task<BookingPlan> PlanCoreAsync(
        string equipeCode, string profilCode, string bureauCode, Func<Profil, TimeRange> rangeFor,
        ModeRencontre? requestedMode, IReadOnlySet<int>? excludedAgentIds, CancellationToken ct)
    {
        // ── 1. Contexte : équipe, profil, bureau demandé et bureaux de débordement ──
        var equipe = await db.Equipes.AsNoTracking().FirstOrDefaultAsync(e => e.Code == equipeCode && e.Actif, ct)
            ?? throw DomainProblemException.NotFound($"Équipe « {equipeCode} » introuvable ou inactive.");
        var profil = await db.Profils.AsNoTracking().FirstOrDefaultAsync(p => p.EquipeId == equipe.Id && p.Code == profilCode && p.Actif, ct)
            ?? throw DomainProblemException.NotFound($"Profil « {profilCode} » introuvable ou inactif pour l'équipe « {equipeCode} ».");
        var range = rangeFor(profil);
        var bureau = await db.Bureaux.AsNoTracking().FirstOrDefaultAsync(b => b.Code == bureauCode, ct)
            ?? throw DomainProblemException.NotFound($"Bureau « {bureauCode} » introuvable.");

        var mode = requestedMode ?? ModesRencontres(profil);
        if (mode is not (ModeRencontre.Virtuel or ModeRencontre.EnPersonne) || !profil.ModesPermis.HasFlag(mode))
            throw DomainProblemException.Invalid(
                $"Le profil « {profil.Code} » n'offre pas ce mode de rencontre (modes offerts : {string.Join(", ", ModesRencontre.Liste(profil.ModesPermis))}).");
        if (mode == ModeRencontre.EnPersonne && string.IsNullOrWhiteSpace(bureau.Adresse))
            throw DomainProblemException.Invalid($"Le bureau « {bureau.Code} » ne reçoit pas en personne.");

        // En personne : uniquement le bureau demandé. Virtuel : débordement possible, l'agent d'un bureau voisin reçoit par Teams.
        var cibles = mode == ModeRencontre.EnPersonne ? [] : await db.BureauDebordements.AsNoTracking()
            .Where(d => d.EquipeId == equipe.Id && d.BureauSourceId == bureau.Id)
            .OrderBy(d => d.Ordre).Select(d => d.BureauCibleId).ToListAsync(ct);
        var ordreIds = new List<int> { bureau.Id };
        ordreIds.AddRange(cibles.Where(id => id != bureau.Id));

        var configs = await db.EquipeBureaux.AsNoTracking().Include(c => c.Bureau)
            .Where(c => c.EquipeId == equipe.Id && ordreIds.Contains(c.BureauId)).ToDictionaryAsync(c => c.BureauId, ct);
        if (!configs.ContainsKey(bureau.Id))
            throw DomainProblemException.NotFound($"Le bureau « {bureauCode} » n'est pas configuré pour l'équipe « {equipeCode} ».");

        // Un bureau de débordement sans configuration d'équipe n'a pas de capacité connue : il est ignoré.
        var offices = ordreIds.Where(configs.ContainsKey).Select(id => ToOffice(configs[id])).ToList();

        var settings = Settings(profil);
        var notBefore = clock.GetUtcNow().AddMinutes(_options.DelaiMinimumMinutes);
        var earliest = range.Start > notBefore ? range.Start : notBefore;
        if (earliest + TimeSpan.FromMinutes(profil.DureeMinutes) > range.End)
            return new BookingPlan(equipe, profil, bureau, mode, []);

        // ── 2. Agents éligibles : actifs, liés au profil, dans l'un des bureaux candidats ──
        var officeIds = offices.Select(o => o.BureauId).ToList();
        var agents = await (from ap in db.AgentProfils.AsNoTracking()
                            join a in db.Agents.AsNoTracking() on ap.AgentId equals a.Id
                            where ap.ProfilId == profil.Id && a.Actif && officeIds.Contains(a.BureauId)
                            select new AgentInfo(a.Id, a.BureauId, a.EntraUserId, ap.Priorite)).ToListAsync(ct);
        if (excludedAgentIds is { Count: > 0 }) agents = [.. agents.Where(a => !excludedAgentIds.Contains(a.AgentId))];

        // ── 3. Charge : rendez-vous confirmés de l'équipe par (bureau assigné, jour local) ──
        var confirmedStarts = await db.RendezVous.AsNoTracking()
            .Where(r => r.EquipeId == equipe.Id && officeIds.Contains(r.BureauAssigneId) && r.Statut == StatutRendezVous.Confirme
                        && r.DebutUtc >= range.Start.AddDays(-1) && r.DebutUtc <= range.End.AddDays(1))
            .Select(r => new { r.BureauAssigneId, r.DebutUtc }).ToListAsync(ct);
        var tzByOffice = offices.ToDictionary(o => o.BureauId, o => o.TimeZone);
        var counts = confirmedStarts
            .GroupBy(r => (r.BureauAssigneId, Day: TimeZones.LocalDay(r.DebutUtc, tzByOffice[r.BureauAssigneId])))
            .ToDictionary(g => g.Key, g => g.Count());

        // ── 4. Occupation des agents : Graph (calendrier Outlook = source de vérité) + rendez-vous SQL ──
        var gridMinutes = _options.GranulariteMinutes;
        var graphStart = TimeZones.FloorToGrid(earliest.AddMinutes(-profil.BufferAvantMinutes), gridMinutes);
        var graphEnd = TimeZones.CeilingToGrid(range.End.AddMinutes(profil.BufferApresMinutes), gridMinutes);
        var busyByAgent = await LoadBusyAsync(agents, graphStart, graphEnd, gridMinutes, ct);

        var slots = SlotPlanner.Plan(new PlanInput(
            offices, agents, busyByAgent,
            ConfirmedCount: (bureauId, day) => counts.GetValueOrDefault((bureauId, day)),
            settings, range, notBefore, gridMinutes, _options.JoursOuvrables.ToHashSet(), _options.EstJourFerme));

        return new BookingPlan(equipe, profil, bureau, mode, slots);
    }

    /// <summary>
    /// Classe les agents libres d'un créneau de façon équitable (voir <see cref="AgentSelector"/>) : jour, semaine, fenêtre glissante
    /// de ±14 jours, puis le moins récemment servi. Tous les rendez-vous non annulés de l'agent comptent, quelle que soit l'équipe,
    /// y compris ceux « En cours » (sinon deux demandes simultanées choisiraient le même agent).
    /// </summary>
    public async Task<IReadOnlyList<AgentInfo>> RankAgentsAsync(PlannedSlot slot, CancellationToken ct = default)
    {
        var tz = slot.Office.TimeZone;
        var day = TimeZones.LocalDay(slot.Range.Start, tz);
        var weekStart = TimeZones.LocalToUtc(TimeZones.StartOfWeek(day), TimeOnly.MinValue, tz);
        var weekEnd = TimeZones.LocalToUtc(TimeZones.StartOfWeek(day).AddDays(7), TimeOnly.MinValue, tz);
        var windowStart = slot.Range.Start.AddDays(-FenetreEquiteJours);
        var windowEnd = slot.Range.Start.AddDays(FenetreEquiteJours);
        var from = weekStart < windowStart ? weekStart : windowStart;
        var to = weekEnd > windowEnd ? weekEnd : windowEnd;
        var ids = slot.FreeAgents.Select(a => a.AgentId).ToList();

        var starts = await db.RendezVous.AsNoTracking()
            .Where(r => ids.Contains(r.AgentId) && r.Statut != StatutRendezVous.Annule && r.DebutUtc >= from && r.DebutUtc < to)
            .Select(r => new { r.AgentId, r.DebutUtc }).ToListAsync(ct);

        var derniers = await db.RendezVous.AsNoTracking()
            .Where(r => ids.Contains(r.AgentId) && r.Statut != StatutRendezVous.Annule)
            .GroupBy(r => r.AgentId)
            .Select(g => new { AgentId = g.Key, Dernier = g.Max(r => r.DateCreationUtc) })
            .ToDictionaryAsync(x => x.AgentId, x => (DateTimeOffset?)x.Dernier, ct);

        var charges = starts.GroupBy(r => r.AgentId).ToDictionary(g => g.Key, g => new AgentWorkload(
            Jour: g.Count(r => TimeZones.LocalDay(r.DebutUtc, tz) == day),
            Semaine: g.Count(r => r.DebutUtc >= weekStart && r.DebutUtc < weekEnd),
            Fenetre: g.Count(r => r.DebutUtc >= windowStart && r.DebutUtc < windowEnd),
            DernierAttribue: derniers.GetValueOrDefault(g.Key)));

        return AgentSelector.Rank(slot.FreeAgents,
            id => charges.TryGetValue(id, out var c) ? c : new AgentWorkload(0, 0, 0, derniers.GetValueOrDefault(id)));
    }

    private async Task<IReadOnlyDictionary<int, IReadOnlyList<TimeRange>>> LoadBusyAsync(
        IReadOnlyList<AgentInfo> agents, DateTimeOffset start, DateTimeOffset end, int gridMinutes, CancellationToken ct)
    {
        var result = new Dictionary<int, IReadOnlyList<TimeRange>>();
        if (agents.Count == 0) return result;

        var schedules = await graph.GetSchedulesAsync([.. agents.Select(a => a.Email)], start, end, gridMinutes, ct);

        var agentIds = agents.Select(a => a.AgentId).ToList();
        var sqlBusy = (await db.RendezVous.AsNoTracking()
                .Where(r => agentIds.Contains(r.AgentId) && r.Statut != StatutRendezVous.Annule && r.DebutUtc < end && r.FinUtc > start)
                .Select(r => new { r.AgentId, r.DebutUtc, r.FinUtc }).ToListAsync(ct))
            .ToLookup(r => r.AgentId, r => new TimeRange(r.DebutUtc, r.FinUtc));

        var expected = AvailabilityView.ExpectedLength(start, end, gridMinutes);
        foreach (var agent in agents)
        {
            var busy = new List<TimeRange>(sqlBusy[agent.AgentId]);
            if (schedules.TryGetValue(agent.Email, out var schedule) && schedule.AvailabilityView is { } view)
            {
                busy.AddRange(AvailabilityView.ParseBusy(view, start, gridMinutes));
                // Vue plus courte que prévu : la partie inconnue est traitée comme occupée.
                if (view.Length < expected) busy.Add(new TimeRange(start.AddMinutes(view.Length * gridMinutes), end));
            }
            else
            {
                busy.Add(new TimeRange(start, end)); // Graph n'a rien retourné pour cet agent : prudence, il est occupé.
            }
            result[agent.AgentId] = busy;
        }
        return result;
    }

    private static ModeRencontre ModesRencontres(Profil p) => ModesRencontre.ParDefaut(p.ModesPermis);

    private static ProfileInfo Settings(Profil p) => new(p.DureeMinutes, p.BufferAvantMinutes, p.BufferApresMinutes);

    private static OfficeInfo ToOffice(EquipeBureau c) => new(
        c.BureauId, c.Bureau!.Code, c.Bureau.Nom, TimeZones.Find(c.Bureau.FuseauHoraire),
        c.Bureau.HeureOuverture, c.Bureau.HeureFermeture,
        Actif: c.Actif && c.Bureau.Actif, c.CapaciteMaxJour, c.SeuilDebordementPct);
}
