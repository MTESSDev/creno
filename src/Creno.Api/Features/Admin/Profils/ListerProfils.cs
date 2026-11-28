using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Creno.Api.Common.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Profils;

/// <summary>
/// Représentation d'un profil, partagée par les slices de lecture et d'écriture des profils.
/// Les agents ne sont PAS inclus (une équipe peut en compter des centaines) : seul leur nombre l'est ;
/// la liste se consulte page par page via <c>/profils/{profilId}/agents</c>.
/// </summary>
public static class ProfilModels
{
    public sealed record ProfilDto(
        int Id, string Code, string Nom, int DureeMinutes, int BufferAvantMinutes, int BufferApresMinutes, bool Actif, int NbAgents,
        IReadOnlyList<string> Modes);

    public static async Task<List<ProfilDto>> LoadAsync(CrenoDbContext db, int equipeId, int? profilId, CancellationToken ct)
    {
        var profils = await db.Profils.AsNoTracking()
            .Where(p => p.EquipeId == equipeId && (profilId == null || p.Id == profilId))
            .OrderBy(p => p.Nom).ToListAsync(ct);
        var ids = profils.Select(p => p.Id).ToList();

        var comptes = await db.AgentProfils.AsNoTracking()
            .Where(ap => ids.Contains(ap.ProfilId))
            .GroupBy(ap => ap.ProfilId)
            .Select(g => new { ProfilId = g.Key, Nombre = g.Count() })
            .ToDictionaryAsync(x => x.ProfilId, x => x.Nombre, ct);

        return [.. profils.Select(p => new ProfilDto(
            p.Id, p.Code, p.Nom, p.DureeMinutes, p.BufferAvantMinutes, p.BufferApresMinutes, p.Actif, comptes.GetValueOrDefault(p.Id),
            ModesRencontre.Liste(p.ModesPermis)))];
    }
}

/// <summary><c>GET /api/admin/equipes/{equipeId}/profils</c> — profils de l'équipe, avec le nombre d'agents affectés.</summary>
public sealed class ListerProfils : IEndpoint
{
    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: false)
            .MapGet("/profils", async (int equipeId, CrenoDbContext db, CancellationToken ct)
                => Results.Ok(await ProfilModels.LoadAsync(db, equipeId, null, ct)))
            .WithName("ListerProfils");
}
