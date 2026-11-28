using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Profils.AgentsDuProfil;

/// <summary>
/// <c>GET /api/admin/equipes/{equipeId}/profils/{profilId}/agents-disponibles?q=&amp;bureauId=&amp;page=&amp;taillePage=</c> —
/// agents actifs du catalogue qui ne sont PAS encore affectés à ce profil, une page à la fois : c'est la liste où l'on choisit qui ajouter.
/// </summary>
public sealed class ListerAgentsDisponibles : IEndpoint
{
    public sealed record AgentDisponibleDto(int AgentId, string NomComplet, string EntraUserId, int BureauId, string BureauCode);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: false)
            .MapGet("/profils/{profilId:int}/agents-disponibles", HandleAsync)
            .WithName("ListerAgentsDisponibles");

    private static async Task<IResult> HandleAsync(int equipeId, int profilId, [AsParameters] ListeQuery q, CrenoDbContext db, CancellationToken ct)
    {
        if (!await ProfilScope.ExisteAsync(db, equipeId, profilId, ct)) return ProfilScope.NonTrouve();

        var page = await (from a in db.Agents.AsNoTracking().Where(a => a.Actif).Filtrer(q)
                          where !db.AgentProfils.Any(ap => ap.ProfilId == profilId && ap.AgentId == a.Id)
                          join b in db.Bureaux.AsNoTracking() on a.BureauId equals b.Id
                          orderby a.NomComplet, a.Id
                          select new AgentDisponibleDto(a.Id, a.NomComplet, a.EntraUserId, a.BureauId, b.Code)).ToPageAsync(q, ct);
        return Results.Ok(page);
    }
}
