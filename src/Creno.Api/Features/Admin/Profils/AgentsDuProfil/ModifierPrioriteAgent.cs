using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Profils.AgentsDuProfil;

/// <summary><c>PUT /api/admin/equipes/{equipeId}/profils/{profilId}/agents/{agentId}</c> — change la priorité d'un agent affecté au profil.</summary>
public sealed class ModifierPrioriteAgent : IEndpoint
{
    public sealed record Request(int Priorite);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: true)
            .MapPut("/profils/{profilId:int}/agents/{agentId:int}", HandleAsync)
            .WithName("ModifierPrioriteAgent");

    private static async Task<IResult> HandleAsync(int equipeId, int profilId, int agentId, Request request, CrenoDbContext db, CancellationToken ct)
    {
        var v = new Validation().Range(nameof(Request.Priorite), request.Priorite, 1, 1000);
        if (!v.IsValid) return v.ToResult();
        if (!await ProfilScope.ExisteAsync(db, equipeId, profilId, ct)) return ProfilScope.NonTrouve();

        int modifies;
        if (db.Database.IsRelational())
        {
            modifies = await db.AgentProfils.Where(ap => ap.ProfilId == profilId && ap.AgentId == agentId)
                .ExecuteUpdateAsync(s => s.SetProperty(ap => ap.Priorite, request.Priorite), ct);
        }
        else
        {
            var ligne = await db.AgentProfils.FirstOrDefaultAsync(ap => ap.ProfilId == profilId && ap.AgentId == agentId, ct);
            if (ligne is not null) { ligne.Priorite = request.Priorite; await db.SaveChangesAsync(ct); }
            modifies = ligne is null ? 0 : 1;
        }
        return modifies == 0
            ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Ressource introuvable", detail: "Cet agent n'est pas affecté à ce profil.")
            : Results.NoContent();
    }
}
