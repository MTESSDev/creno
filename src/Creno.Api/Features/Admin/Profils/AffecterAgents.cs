using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Profils;

/// <summary>
/// <c>PUT /api/admin/equipes/{equipeId}/profils/{profilId}/agents</c> — remplace l'ensemble des agents (N:N) et leurs priorités.
/// Un agent peut être affecté à des profils de plusieurs équipes ; seules les affectations de CE profil sont touchées.
/// Remplacement COMPLET (import, synchronisation) : l'interface passe par les routes incrémentales de <c>AgentsDuProfil/</c>
/// (listes paginées, ajout/retrait par lots), car une équipe peut compter des centaines d'agents.
/// </summary>
public sealed class AffecterAgents : IEndpoint
{
    public sealed record AffectationDto(int AgentId, int Priorite);

    public sealed record Request(List<AffectationDto>? Agents);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: true)
            .MapPut("/profils/{profilId:int}/agents", HandleAsync)
            .WithName("AffecterAgents");

    private static async Task<IResult> HandleAsync(int equipeId, int profilId, Request request, CrenoDbContext db, CancellationToken ct)
    {
        var affectations = request.Agents;
        var v = new Validation();
        if (affectations is null) v.Add(nameof(Request.Agents), "Liste obligatoire (peut être vide).");
        else
        {
            if (affectations.GroupBy(a => a.AgentId).Any(g => g.Count() > 1)) v.Add(nameof(Request.Agents), "Un agent ne peut apparaître qu'une fois.");
            if (affectations.Any(a => a.Priorite is < 1 or > 1000)) v.Add(nameof(Request.Agents), "Chaque priorité doit être entre 1 et 1000.");
        }
        if (!v.IsValid) return v.ToResult();

        if (!await db.Profils.AnyAsync(p => p.Id == profilId && p.EquipeId == equipeId, ct))
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Ressource introuvable", detail: "Profil introuvable pour cette équipe.");

        var agentIds = affectations!.Select(a => a.AgentId).ToList();
        var existants = await db.Agents.Where(a => agentIds.Contains(a.Id)).Select(a => a.Id).ToListAsync(ct);
        var inconnus = agentIds.Except(existants).ToList();
        if (inconnus.Count > 0)
            return Results.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Requête non traitable",
                detail: $"Agent(s) introuvable(s) : {string.Join(", ", inconnus)}.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.AgentProfils.Where(ap => ap.ProfilId == profilId).ExecuteDeleteAsync(ct);
        db.AgentProfils.AddRange(affectations!.Select(a => new AgentProfil { ProfilId = profilId, AgentId = a.AgentId, Priorite = a.Priorite }));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return Results.Ok((await ProfilModels.LoadAsync(db, equipeId, profilId, ct)).Single());
    }
}
