using Creno.Api.Common.Auth;
using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Agents;

/// <summary>
/// <c>GET /api/admin/agents?q=&amp;bureauId=&amp;page=&amp;taillePage=</c> — catalogue des agents (transversal), paginé côté serveur.
/// Réservé aux membres d'au moins une équipe. Ne révèle pas les affectations des autres équipes.
/// </summary>
public sealed class ListerAgents : IEndpoint
{
    public sealed record AgentDto(int Id, string EntraUserId, string NomComplet, int BureauId, string BureauCode, bool Actif);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/admin/agents", HandleAsync)
            .RequireAuthorization(Policies.Admin)
            .WithTags("Admin")
            .WithName("ListerAgents");

    private static async Task<IResult> HandleAsync([AsParameters] ListeQuery q, ICurrentUser user, CrenoDbContext db, CancellationToken ct)
    {
        if (user.UserId is not { } upn) return Results.Unauthorized();
        if (!await db.EquipeMembres.AnyAsync(m => m.EntraUserId == upn, ct))
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Accès refusé", detail: "Vous n'êtes membre d'aucune équipe.");

        var page = await (from a in db.Agents.AsNoTracking().Where(a => a.Actif).Filtrer(q)
                          join b in db.Bureaux.AsNoTracking() on a.BureauId equals b.Id
                          orderby a.NomComplet, a.Id
                          select new AgentDto(a.Id, a.EntraUserId, a.NomComplet, a.BureauId, b.Code, a.Actif)).ToPageAsync(q, ct);
        return Results.Ok(page);
    }
}
