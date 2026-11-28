using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Profils.AgentsDuProfil;

/// <summary>
/// <c>POST /api/admin/equipes/{equipeId}/profils/{profilId}/agents</c> — ajoute des agents au profil (ou met à jour leur priorité
/// s'ils y sont déjà), jusqu'à <see cref="MaxParRequete"/> par appel. Les autres affectations du profil ne sont pas touchées.
/// </summary>
public sealed class AjouterAgents : IEndpoint
{
    public const int MaxParRequete = 500;

    public sealed record AffectationDto(int AgentId, int Priorite);

    public sealed record Request(List<AffectationDto>? Agents);

    public sealed record Response(int Ajoutes, int Modifies);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: true)
            .MapPost("/profils/{profilId:int}/agents", HandleAsync)
            .WithName("AjouterAgents");

    private static async Task<IResult> HandleAsync(int equipeId, int profilId, Request request, CrenoDbContext db, CancellationToken ct)
    {
        var agents = request.Agents;
        var v = new Validation();
        if (agents is null or { Count: 0 }) v.Add(nameof(Request.Agents), "Au moins un agent est obligatoire.");
        else
        {
            if (agents.Count > MaxParRequete) v.Add(nameof(Request.Agents), $"Au plus {MaxParRequete} agents par requête.");
            if (agents.GroupBy(a => a.AgentId).Any(g => g.Count() > 1)) v.Add(nameof(Request.Agents), "Un agent ne peut apparaître qu'une fois.");
            if (agents.Any(a => a.Priorite is < 1 or > 1000)) v.Add(nameof(Request.Agents), "Chaque priorité doit être entre 1 et 1000.");
        }
        if (!v.IsValid) return v.ToResult();

        if (!await ProfilScope.ExisteAsync(db, equipeId, profilId, ct)) return ProfilScope.NonTrouve();

        var ids = agents!.Select(a => a.AgentId).ToList();
        var actifs = await db.Agents.Where(a => ids.Contains(a.Id) && a.Actif).Select(a => a.Id).ToListAsync(ct);
        var inconnus = ids.Except(actifs).ToList();
        if (inconnus.Count > 0)
            return Results.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Requête non traitable",
                detail: $"Agent(s) introuvable(s) ou inactif(s) : {string.Join(", ", inconnus.Take(10))}{(inconnus.Count > 10 ? "…" : "")}.");

        var existants = await db.AgentProfils.Where(ap => ap.ProfilId == profilId && ids.Contains(ap.AgentId)).ToDictionaryAsync(ap => ap.AgentId, ct);
        int ajoutes = 0, modifies = 0;
        foreach (var a in agents!)
        {
            if (existants.TryGetValue(a.AgentId, out var ap)) { ap.Priorite = a.Priorite; modifies++; }
            else { db.AgentProfils.Add(new AgentProfil { ProfilId = profilId, AgentId = a.AgentId, Priorite = a.Priorite }); ajoutes++; }
        }
        await db.SaveChangesAsync(ct);
        return Results.Ok(new Response(ajoutes, modifies));
    }
}
