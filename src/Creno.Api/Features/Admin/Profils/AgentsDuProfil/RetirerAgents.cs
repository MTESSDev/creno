using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Profils.AgentsDuProfil;

/// <summary>
/// <c>POST /api/admin/equipes/{equipeId}/profils/{profilId}/agents/retirer</c> — retire plusieurs agents du profil d'un coup
/// (les rendez-vous déjà pris ne sont pas touchés). Jusqu'à <see cref="AjouterAgents.MaxParRequete"/> agents par appel.
/// </summary>
public sealed class RetirerAgents : IEndpoint
{
    public sealed record Request(List<int>? AgentIds);

    public sealed record Response(int Retires);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: true)
            .MapPost("/profils/{profilId:int}/agents/retirer", HandleAsync)
            .WithName("RetirerAgents");

    private static async Task<IResult> HandleAsync(int equipeId, int profilId, Request request, CrenoDbContext db, CancellationToken ct)
    {
        var ids = request.AgentIds?.Distinct().ToList() ?? [];
        var v = new Validation();
        if (ids.Count == 0) v.Add(nameof(Request.AgentIds), "Au moins un agent est obligatoire.");
        if (ids.Count > AjouterAgents.MaxParRequete) v.Add(nameof(Request.AgentIds), $"Au plus {AjouterAgents.MaxParRequete} agents par requête.");
        if (!v.IsValid) return v.ToResult();
        if (!await ProfilScope.ExisteAsync(db, equipeId, profilId, ct)) return ProfilScope.NonTrouve();

        var retires = await db.AgentProfils.Where(ap => ap.ProfilId == profilId && ids.Contains(ap.AgentId)).SupprimerAsync(db, ct);
        return Results.Ok(new Response(retires));
    }
}

/// <summary><c>DELETE /api/admin/equipes/{equipeId}/profils/{profilId}/agents/{agentId}</c> — retire un agent du profil.</summary>
public sealed class RetirerAgent : IEndpoint
{
    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: true)
            .MapDelete("/profils/{profilId:int}/agents/{agentId:int}", HandleAsync)
            .WithName("RetirerAgent");

    private static async Task<IResult> HandleAsync(int equipeId, int profilId, int agentId, CrenoDbContext db, CancellationToken ct)
    {
        if (!await ProfilScope.ExisteAsync(db, equipeId, profilId, ct)) return ProfilScope.NonTrouve();
        var retires = await db.AgentProfils.Where(ap => ap.ProfilId == profilId && ap.AgentId == agentId).SupprimerAsync(db, ct);
        return retires == 0
            ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Ressource introuvable", detail: "Cet agent n'est pas affecté à ce profil.")
            : Results.NoContent();
    }
}
