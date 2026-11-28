using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Profils.AgentsDuProfil;

/// <summary>Vérifie qu'un profil appartient bien à l'équipe de la route (cloisonnement) avant toute lecture ou écriture d'affectations.</summary>
public static class ProfilScope
{
    public static Task<bool> ExisteAsync(CrenoDbContext db, int equipeId, int profilId, CancellationToken ct)
        => db.Profils.AnyAsync(p => p.Id == profilId && p.EquipeId == equipeId, ct);

    public static IResult NonTrouve() =>
        Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Ressource introuvable", detail: "Profil introuvable pour cette équipe.");
}

/// <summary>
/// <c>GET /api/admin/equipes/{equipeId}/profils/{profilId}/agents?q=&amp;bureauId=&amp;page=&amp;taillePage=</c> —
/// agents affectés au profil, une page à la fois (recherche par nom ou courriel, filtre par bureau), triés par priorité puis nom.
/// </summary>
public sealed class ListerAgentsDuProfil : IEndpoint
{
    public sealed record AgentAffecteDto(int AgentId, string NomComplet, string EntraUserId, int BureauId, string BureauCode, bool Actif, int Priorite);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: false)
            .MapGet("/profils/{profilId:int}/agents", HandleAsync)
            .WithName("ListerAgentsDuProfil");

    private static async Task<IResult> HandleAsync(int equipeId, int profilId, [AsParameters] ListeQuery q, CrenoDbContext db, CancellationToken ct)
    {
        if (!await ProfilScope.ExisteAsync(db, equipeId, profilId, ct)) return ProfilScope.NonTrouve();

        // Pas de filtre « Actif » ici : un agent devenu inactif reste visible pour pouvoir être retiré du profil.
        var page = await (from ap in db.AgentProfils.AsNoTracking().Where(ap => ap.ProfilId == profilId)
                          join a in db.Agents.AsNoTracking().Filtrer(q) on ap.AgentId equals a.Id
                          join b in db.Bureaux.AsNoTracking() on a.BureauId equals b.Id
                          orderby ap.Priorite, a.NomComplet, a.Id
                          select new AgentAffecteDto(a.Id, a.NomComplet, a.EntraUserId, a.BureauId, b.Code, a.Actif, ap.Priorite)).ToPageAsync(q, ct);
        return Results.Ok(page);
    }
}
