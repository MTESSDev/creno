using Creno.Api.Common.Auth;
using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Equipes;

/// <summary><c>GET /api/admin/equipes</c> — équipes auxquelles l'utilisateur courant a accès, avec son rôle.</summary>
public sealed class ListerEquipes : IEndpoint
{
    public sealed record EquipeDto(int Id, string Code, string Nom, string LigneAffaires, string Role);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/admin/equipes", HandleAsync)
            .RequireAuthorization(Policies.Admin)
            .WithTags("Admin")
            .WithName("ListerEquipes");

    private static async Task<IResult> HandleAsync(ICurrentUser user, CrenoDbContext db, CancellationToken ct)
    {
        if (user.UserId is not { } upn) return Results.Unauthorized();

        var equipes = await (from m in db.EquipeMembres.AsNoTracking()
                             join e in db.Equipes.AsNoTracking() on m.EquipeId equals e.Id
                             where m.EntraUserId == upn && e.Actif
                             orderby e.Nom
                             select new { e.Id, e.Code, e.Nom, e.LigneAffaires, m.Role }).ToListAsync(ct);

        return Results.Ok(equipes.Select(e => new EquipeDto(e.Id, e.Code, e.Nom, e.LigneAffaires, e.Role.ToString())));
    }
}
