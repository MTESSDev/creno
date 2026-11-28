using Creno.Api.Common.Auth;
using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Creno.Api.Common.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Creno.Api.Features.Admin.Dashboard;

/// <summary>
/// <c>GET /api/admin/equipes/{equipeId}/dashboard?date=</c> — charge par bureau pour le jour, débordements actifs
/// et rendez-vous de la semaine, strictement limités à l'équipe.
/// </summary>
public sealed class ObtenirDashboard : IEndpoint
{
    public sealed record Query(DateOnly? Date);

    /// <summary><c>Normal</c>, <c>Approche</c> (à moins de 10 points du seuil), <c>Atteint</c> (débordement actif) ou <c>Plein</c>.</summary>
    public sealed record ChargeBureauDto(
        int BureauId, string Code, string Nom, string FuseauHoraire, bool Actif,
        int CapaciteMaxJour, int SeuilDebordementPct, int Confirmes, double ChargePct, string Etat);

    public sealed record DebordementDto(int BureauDemandeId, string BureauDemandeCode, int BureauAssigneId, string BureauAssigneCode, int Nombre);

    public sealed record RefDto(int Id, string Code, string Nom);

    public sealed record RendezVousDto(
        Guid Id, DateTimeOffset DebutUtc, DateTimeOffset FinUtc, string Statut, bool EstDebordement, string Mode,
        RefDto Profil, RefDto BureauDemande, RefDto BureauAssigne, string FuseauHoraire,
        int AgentId, string AgentNom, string ClientReferenceExterne, string ClientNom, string ClientCourriel);

    public sealed record Response(
        DateOnly Date, DateOnly SemaineDu, DateOnly SemaineAu,
        IReadOnlyList<ChargeBureauDto> Bureaux, IReadOnlyList<DebordementDto> Debordements, IReadOnlyList<RendezVousDto> RendezVous);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: false)
            .MapGet("/dashboard", HandleAsync)
            .WithName("ObtenirDashboard");

    private static async Task<IResult> HandleAsync(
        int equipeId, [AsParameters] Query q, CrenoDbContext db, IOptions<BookingOptions> options, TimeProvider clock, CancellationToken ct)
    {
        var defaultTz = TimeZones.Find(options.Value.FuseauParDefaut);
        var date = q.Date ?? TimeZones.LocalDay(clock.GetUtcNow(), defaultTz);
        var weekStart = TimeZones.StartOfWeek(date);
        var weekEnd = weekStart.AddDays(6);

        var debut = TimeZones.LocalToUtc(weekStart, TimeOnly.MinValue, defaultTz);
        var fin = TimeZones.LocalToUtc(weekEnd.AddDays(1), TimeOnly.MinValue, defaultTz);

        var configs = await db.EquipeBureaux.AsNoTracking().Include(c => c.Bureau)
            .Where(c => c.EquipeId == equipeId).OrderBy(c => c.Bureau!.Nom).ToListAsync(ct);

        // Fenêtre élargie d'un jour de chaque côté : le « jour » d'un bureau suit son propre fuseau.
        var rdvRows = await (from r in db.RendezVous.AsNoTracking()
                             join p in db.Profils.AsNoTracking() on r.ProfilId equals p.Id
                             join a in db.Agents.AsNoTracking() on r.AgentId equals a.Id
                             join bd in db.Bureaux.AsNoTracking() on r.BureauDemandeId equals bd.Id
                             join ba in db.Bureaux.AsNoTracking() on r.BureauAssigneId equals ba.Id
                             where r.EquipeId == equipeId && r.DebutUtc >= debut.AddDays(-1) && r.DebutUtc < fin.AddDays(1)
                             orderby r.DebutUtc
                             select new { r, p, a, bd, ba }).ToListAsync(ct);

        var confirmedToday = rdvRows
            .Where(x => x.r.Statut == StatutRendezVous.Confirme
                        && TimeZones.LocalDay(x.r.DebutUtc, TimeZones.Find(x.ba.FuseauHoraire)) == date)
            .ToList();

        var bureaux = configs.Select(c =>
        {
            var confirmes = confirmedToday.Count(x => x.r.BureauAssigneId == c.BureauId);
            var pct = Math.Round(LoadCalculator.ChargePct(confirmes, c.CapaciteMaxJour), 1);
            var etat = confirmes >= c.CapaciteMaxJour ? "Plein"
                : LoadCalculator.SeuilAtteint(confirmes, c.CapaciteMaxJour, c.SeuilDebordementPct) ? "Atteint"
                : LoadCalculator.SeuilAtteint(confirmes, c.CapaciteMaxJour, Math.Max(1, c.SeuilDebordementPct - 10)) ? "Approche"
                : "Normal";
            return new ChargeBureauDto(c.BureauId, c.Bureau!.Code, c.Bureau.Nom, c.Bureau.FuseauHoraire,
                c.Actif && c.Bureau.Actif, c.CapaciteMaxJour, c.SeuilDebordementPct, confirmes, pct, etat);
        }).ToList();

        var debordements = confirmedToday
            .Where(x => x.r.EstDebordement)
            .GroupBy(x => (x.r.BureauDemandeId, DemandeCode: x.bd.Code, x.r.BureauAssigneId, AssigneCode: x.ba.Code))
            .Select(g => new DebordementDto(g.Key.BureauDemandeId, g.Key.DemandeCode, g.Key.BureauAssigneId, g.Key.AssigneCode, g.Count()))
            .OrderByDescending(d => d.Nombre).ToList();

        var rendezVous = rdvRows
            .Where(x => x.r.DebutUtc >= debut && x.r.DebutUtc < fin)
            .Select(x => new RendezVousDto(
                x.r.Id, x.r.DebutUtc, x.r.FinUtc, x.r.Statut.ToString(), x.r.EstDebordement, ModesRencontre.Texte(x.r.Mode),
                new RefDto(x.p.Id, x.p.Code, x.p.Nom),
                new RefDto(x.bd.Id, x.bd.Code, x.bd.Nom),
                new RefDto(x.ba.Id, x.ba.Code, x.ba.Nom), x.ba.FuseauHoraire,
                x.a.Id, x.a.NomComplet, x.r.ClientReferenceExterne, x.r.ClientNom, x.r.ClientCourriel))
            .ToList();

        return Results.Ok(new Response(date, weekStart, weekEnd, bureaux, debordements, rendezVous));
    }
}
