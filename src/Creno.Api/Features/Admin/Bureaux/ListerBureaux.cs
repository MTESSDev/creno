using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Bureaux;

/// <summary>Configuration d'un bureau pour une équipe (capacité, seuil, ordre de débordement), partagée par les slices de lecture et d'écriture.</summary>
public static class BureauModels
{
    public sealed record CibleDto(int Ordre, int BureauId, string Code, string Nom);

    public sealed record BureauConfigDto(
        int BureauId, string Code, string Nom, string FuseauHoraire, string? Adresse, string HeureOuverture, string HeureFermeture,
        bool Configure, int? CapaciteMaxJour, int? SeuilDebordementPct, bool? Actif, IReadOnlyList<CibleDto> Debordement);

    public static async Task<List<BureauConfigDto>> LoadAsync(CrenoDbContext db, int equipeId, int? bureauId, CancellationToken ct)
    {
        var bureaux = await db.Bureaux.AsNoTracking()
            .Where(b => b.Actif && (bureauId == null || b.Id == bureauId)).OrderBy(b => b.Nom).ToListAsync(ct);
        var configs = (await db.EquipeBureaux.AsNoTracking().Where(c => c.EquipeId == equipeId).ToListAsync(ct))
            .ToDictionary(c => c.BureauId);
        var regles = await (from d in db.BureauDebordements.AsNoTracking()
                            join cible in db.Bureaux.AsNoTracking() on d.BureauCibleId equals cible.Id
                            where d.EquipeId == equipeId
                            orderby d.Ordre
                            select new { d.BureauSourceId, Cible = new CibleDto(d.Ordre, cible.Id, cible.Code, cible.Nom) }).ToListAsync(ct);
        var parSource = regles.ToLookup(r => r.BureauSourceId, r => r.Cible);

        return [.. bureaux.Select(b =>
        {
            configs.TryGetValue(b.Id, out var c);
            return new BureauConfigDto(
                b.Id, b.Code, b.Nom, b.FuseauHoraire, b.Adresse, b.HeureOuverture.ToString("HH:mm"), b.HeureFermeture.ToString("HH:mm"),
                Configure: c is not null, c?.CapaciteMaxJour, c?.SeuilDebordementPct, c?.Actif, [.. parSource[b.Id]]);
        })];
    }
}

/// <summary><c>GET /api/admin/equipes/{equipeId}/bureaux</c> — bureaux avec la configuration propre à l'équipe.</summary>
public sealed class ListerBureaux : IEndpoint
{
    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: false)
            .MapGet("/bureaux", async (int equipeId, CrenoDbContext db, CancellationToken ct)
                => Results.Ok(await BureauModels.LoadAsync(db, equipeId, null, ct)))
            .WithName("ListerBureaux");
}

/// <summary><c>GET /api/admin/equipes/{equipeId}/bureaux/{bureauId}/config</c>.</summary>
public sealed class ObtenirBureauConfig : IEndpoint
{
    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: false)
            .MapGet("/bureaux/{bureauId:int}/config", async (int equipeId, int bureauId, CrenoDbContext db, CancellationToken ct) =>
            {
                var config = (await BureauModels.LoadAsync(db, equipeId, bureauId, ct)).FirstOrDefault();
                return config is null
                    ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Ressource introuvable", detail: "Bureau introuvable.")
                    : Results.Ok(config);
            })
            .WithName("ObtenirBureauConfig");
}
