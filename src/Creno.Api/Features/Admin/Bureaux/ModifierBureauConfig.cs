using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Bureaux;

/// <summary>
/// <c>PUT /api/admin/equipes/{equipeId}/bureaux/{bureauId}/config</c> — capacité, seuil de débordement et ordre des bureaux
/// de débordement (de la source <c>bureauId</c> vers chaque cible, dans l'ordre fourni). Propre à l'équipe.
/// </summary>
public sealed class ModifierBureauConfig : IEndpoint
{
    /// <param name="Debordement">Identifiants des bureaux cibles, du plus prioritaire au moins prioritaire.</param>
    public sealed record Request(int CapaciteMaxJour, int SeuilDebordementPct, bool Actif, List<int>? Debordement);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: true)
            .MapPut("/bureaux/{bureauId:int}/config", HandleAsync)
            .WithName("ModifierBureauConfig");

    private static async Task<IResult> HandleAsync(int equipeId, int bureauId, Request request, CrenoDbContext db, CancellationToken ct)
    {
        var cibles = request.Debordement ?? [];
        var v = new Validation()
            .Range(nameof(Request.CapaciteMaxJour), request.CapaciteMaxJour, 1, 1000)
            .Range(nameof(Request.SeuilDebordementPct), request.SeuilDebordementPct, 1, 100);
        if (cibles.Distinct().Count() != cibles.Count) v.Add(nameof(Request.Debordement), "Un bureau ne peut apparaître qu'une fois.");
        if (cibles.Contains(bureauId)) v.Add(nameof(Request.Debordement), "Un bureau ne peut pas déborder vers lui-même.");
        if (!v.IsValid) return v.ToResult();

        if (!await db.Bureaux.AnyAsync(b => b.Id == bureauId && b.Actif, ct))
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Ressource introuvable", detail: "Bureau introuvable.");

        // Une cible doit avoir une configuration dans l'équipe (sinon sa capacité et sa charge sont inconnues),
        // sauf si elle est créée dans le même appel : on l'exige donc déjà configurée.
        var configures = await db.EquipeBureaux.Where(c => c.EquipeId == equipeId && cibles.Contains(c.BureauId))
            .Select(c => c.BureauId).ToListAsync(ct);
        var nonConfigures = cibles.Except(configures).ToList();
        if (nonConfigures.Count > 0)
            return Results.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Requête non traitable",
                detail: $"Bureau(x) non configuré(s) pour cette équipe : {string.Join(", ", nonConfigures)}. Configurez d'abord leur capacité.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var config = await db.EquipeBureaux.FirstOrDefaultAsync(c => c.EquipeId == equipeId && c.BureauId == bureauId, ct);
        if (config is null)
            db.EquipeBureaux.Add(config = new EquipeBureau { EquipeId = equipeId, BureauId = bureauId });
        config.CapaciteMaxJour = request.CapaciteMaxJour;
        config.SeuilDebordementPct = request.SeuilDebordementPct;
        config.Actif = request.Actif;

        // Suppression puis réinsertion : évite les violations transitoires de l'unicité (équipe, source, ordre) lors d'un réordonnancement.
        await db.BureauDebordements.Where(d => d.EquipeId == equipeId && d.BureauSourceId == bureauId).ExecuteDeleteAsync(ct);
        db.BureauDebordements.AddRange(cibles.Select((cibleId, i) => new BureauDebordement
        {
            EquipeId = equipeId, BureauSourceId = bureauId, BureauCibleId = cibleId, Ordre = i + 1,
        }));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return Results.Ok((await BureauModels.LoadAsync(db, equipeId, bureauId, ct)).Single());
    }
}
