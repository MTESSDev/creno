using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Profils.AgentsDuProfil;

/// <summary>
/// <c>POST /api/admin/equipes/{equipeId}/profils/{profilId}/agents/par-filtre</c> — ajoute au profil TOUS les agents actifs
/// qui correspondent à la recherche / au bureau et n'y sont pas déjà (ex. « tous les agents du bureau 215 »).
/// Évite de cocher des centaines de lignes ; l'interface demande une confirmation avec le nombre exact.
/// </summary>
public sealed class AjouterAgentsParFiltre : IEndpoint
{
    public const int MaxAjouts = 5000;

    public sealed record Request(string? Q, int? BureauId, int Priorite);

    public sealed record Response(int Ajoutes);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: true)
            .MapPost("/profils/{profilId:int}/agents/par-filtre", HandleAsync)
            .WithName("AjouterAgentsParFiltre");

    private static async Task<IResult> HandleAsync(int equipeId, int profilId, Request request, CrenoDbContext db, CancellationToken ct)
    {
        var v = new Validation().Range(nameof(Request.Priorite), request.Priorite, 1, 1000);
        if (!v.IsValid) return v.ToResult();
        if (!await ProfilScope.ExisteAsync(db, equipeId, profilId, ct)) return ProfilScope.NonTrouve();

        var filtre = new ListeQuery(request.Q, request.BureauId, null, null);
        var ids = await db.Agents.AsNoTracking().Where(a => a.Actif).Filtrer(filtre)
            .Where(a => !db.AgentProfils.Any(ap => ap.ProfilId == profilId && ap.AgentId == a.Id))
            .Select(a => a.Id).Take(MaxAjouts + 1).ToListAsync(ct);
        if (ids.Count > MaxAjouts)
            return Results.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Requête non traitable",
                detail: $"Plus de {MaxAjouts} agents correspondent : précisez la recherche.");

        db.AgentProfils.AddRange(ids.Select(id => new AgentProfil { ProfilId = profilId, AgentId = id, Priorite = request.Priorite }));
        await db.SaveChangesAsync(ct);
        return Results.Ok(new Response(ids.Count));
    }
}
