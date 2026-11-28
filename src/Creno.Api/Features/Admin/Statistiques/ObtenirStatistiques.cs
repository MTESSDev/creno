using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Creno.Api.Common.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Creno.Api.Features.Admin.Statistiques;

/// <summary>
/// <c>GET /api/admin/equipes/{equipeId}/statistiques?du=&amp;au=</c> — répartition des rendez-vous de l'équipe sur une période :
/// par bureau (demandé vs assigné, débordements), par profil, par agent et par jour. Jours calculés au fuseau par défaut.
/// </summary>
public sealed class ObtenirStatistiques : IEndpoint
{
    private const int MaxJours = 366;

    public sealed record Query(DateOnly? Du, DateOnly? Au);

    public sealed record TotauxDto(int Total, int Confirmes, int Annules, int Debordements, double TauxDebordementPct);

    /// <param name="Assignes">Rendez-vous confirmés traités dans ce bureau.</param>
    /// <param name="Demandes">Rendez-vous confirmés demandés pour ce bureau (par les clients).</param>
    /// <param name="DebordementsRecus">Assignés ici alors qu'un autre bureau était demandé.</param>
    /// <param name="DebordementsEnvoyes">Demandés ici mais assignés à un autre bureau.</param>
    public sealed record BureauStatDto(
        int BureauId, string Code, string Nom, int Assignes, int Demandes, int DebordementsRecus, int DebordementsEnvoyes, double PartAssignesPct);

    public sealed record ProfilStatDto(int ProfilId, string Code, string Nom, int Confirmes, int Annules, int Debordements, double PartPct);

    public sealed record AgentStatDto(int AgentId, string Nom, int BureauId, string BureauCode, int Confirmes, double PartPct);

    public sealed record JourStatDto(DateOnly Date, int Confirmes, int Debordements);

    public sealed record FluxDto(int BureauDemandeId, string BureauDemandeCode, int BureauAssigneId, string BureauAssigneCode, int Nombre);

    public sealed record Response(
        DateOnly Du, DateOnly Au, TotauxDto Totaux,
        IReadOnlyList<BureauStatDto> ParBureau, IReadOnlyList<ProfilStatDto> ParProfil, IReadOnlyList<AgentStatDto> ParAgent,
        IReadOnlyList<JourStatDto> ParJour, IReadOnlyList<FluxDto> Flux);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: false)
            .MapGet("/statistiques", HandleAsync)
            .WithName("ObtenirStatistiques");

    private static async Task<IResult> HandleAsync(
        int equipeId, [AsParameters] Query q, CrenoDbContext db, IOptions<BookingOptions> options, TimeProvider clock, CancellationToken ct)
    {
        var tz = TimeZones.Find(options.Value.FuseauParDefaut);
        var aujourdhui = TimeZones.LocalDay(clock.GetUtcNow(), tz);
        var au = q.Au ?? aujourdhui;
        var du = q.Du ?? au.AddDays(-29);

        var v = new Validation();
        if (du > au) v.Add(nameof(Query.Du), "Doit précéder ou égaler « au ».");
        else if (au.DayNumber - du.DayNumber + 1 > MaxJours) v.Add(nameof(Query.Au), $"La période ne peut pas dépasser {MaxJours} jours.");
        if (!v.IsValid) return v.ToResult();

        var debut = TimeZones.LocalToUtc(du, TimeOnly.MinValue, tz);
        var fin = TimeZones.LocalToUtc(au.AddDays(1), TimeOnly.MinValue, tz);

        var lignes = await (from r in db.RendezVous.AsNoTracking()
                            join a in db.Agents.AsNoTracking() on r.AgentId equals a.Id
                            join ab in db.Bureaux.AsNoTracking() on a.BureauId equals ab.Id
                            where r.EquipeId == equipeId && r.DebutUtc >= debut && r.DebutUtc < fin && r.Statut != StatutRendezVous.EnCours
                            select new
                            {
                                r.Statut, r.EstDebordement, r.DebutUtc, r.ProfilId, r.BureauDemandeId, r.BureauAssigneId,
                                AgentId = a.Id, AgentNom = a.NomComplet, AgentBureauId = a.BureauId, AgentBureauCode = ab.Code,
                            }).ToListAsync(ct);

        var bureaux = await db.Bureaux.AsNoTracking().ToDictionaryAsync(b => b.Id, ct);
        var profils = await db.Profils.AsNoTracking().Where(p => p.EquipeId == equipeId).ToDictionaryAsync(p => p.Id, ct);

        var confirmes = lignes.Where(l => l.Statut == StatutRendezVous.Confirme).ToList();
        var annules = lignes.Count - confirmes.Count;
        var debordements = confirmes.Count(l => l.EstDebordement);

        static double Pct(int partie, int total) => total == 0 ? 0 : Math.Round(partie * 100.0 / total, 1);

        var parBureau = bureaux.Values
            .Select(b => new BureauStatDto(
                b.Id, b.Code, b.Nom,
                Assignes: confirmes.Count(l => l.BureauAssigneId == b.Id),
                Demandes: confirmes.Count(l => l.BureauDemandeId == b.Id),
                DebordementsRecus: confirmes.Count(l => l.BureauAssigneId == b.Id && l.EstDebordement),
                DebordementsEnvoyes: confirmes.Count(l => l.BureauDemandeId == b.Id && l.EstDebordement),
                PartAssignesPct: Pct(confirmes.Count(l => l.BureauAssigneId == b.Id), confirmes.Count)))
            .Where(b => b.Assignes > 0 || b.Demandes > 0)
            .OrderByDescending(b => b.Assignes).ThenBy(b => b.Code).ToList();

        var parProfil = profils.Values
            .Select(p => new ProfilStatDto(
                p.Id, p.Code, p.Nom,
                Confirmes: confirmes.Count(l => l.ProfilId == p.Id),
                Annules: lignes.Count(l => l.ProfilId == p.Id && l.Statut == StatutRendezVous.Annule),
                Debordements: confirmes.Count(l => l.ProfilId == p.Id && l.EstDebordement),
                PartPct: Pct(confirmes.Count(l => l.ProfilId == p.Id), confirmes.Count)))
            .OrderByDescending(p => p.Confirmes).ThenBy(p => p.Code).ToList();

        var parAgent = confirmes
            .GroupBy(l => (l.AgentId, l.AgentNom, l.AgentBureauId, l.AgentBureauCode))
            .Select(g => new AgentStatDto(g.Key.AgentId, g.Key.AgentNom, g.Key.AgentBureauId, g.Key.AgentBureauCode, g.Count(), Pct(g.Count(), confirmes.Count)))
            .OrderByDescending(a => a.Confirmes).ThenBy(a => a.Nom).ToList();

        var parJour = confirmes
            .GroupBy(l => TimeZones.LocalDay(l.DebutUtc, tz))
            .Select(g => new JourStatDto(g.Key, g.Count(), g.Count(l => l.EstDebordement)))
            .OrderBy(j => j.Date).ToList();

        var flux = confirmes
            .Where(l => l.EstDebordement)
            .GroupBy(l => (l.BureauDemandeId, l.BureauAssigneId))
            .Select(g => new FluxDto(g.Key.BureauDemandeId, bureaux[g.Key.BureauDemandeId].Code, g.Key.BureauAssigneId, bureaux[g.Key.BureauAssigneId].Code, g.Count()))
            .OrderByDescending(f => f.Nombre).ToList();

        return Results.Ok(new Response(
            du, au, new TotauxDto(lignes.Count, confirmes.Count, annules, debordements, Pct(debordements, confirmes.Count)),
            parBureau, parProfil, parAgent, parJour, flux));
    }
}
