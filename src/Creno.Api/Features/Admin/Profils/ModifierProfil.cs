using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Creno.Api.Common.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Profils;

/// <summary>
/// <c>PUT /api/admin/equipes/{equipeId}/profils/{profilId}</c> — modifie nom, durée, buffers et état d'un profil de l'équipe.
/// Le code est immuable : les portails et l'orchestrateur le référencent.
/// </summary>
public sealed class ModifierProfil : IEndpoint
{
    /// <param name="Modes">Modes de rencontre offerts ; absent : inchangés.</param>
    public sealed record Request(string? Nom, int DureeMinutes, int BufferAvantMinutes, int BufferApresMinutes, bool Actif, IReadOnlyList<string>? Modes = null);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: true)
            .MapPut("/profils/{profilId:int}", HandleAsync)
            .WithName("ModifierProfil");

    private static async Task<IResult> HandleAsync(int equipeId, int profilId, Request request, CrenoDbContext db, CancellationToken ct)
    {
        var v = ProfilValidation.Validate(request.Nom, request.DureeMinutes, request.BufferAvantMinutes, request.BufferApresMinutes);
        ModeRencontre? modes = ModesRencontre.VersMasque(request.Modes);
        if (request.Modes is not null && modes is null)
            v.Add(nameof(Request.Modes), $"Au moins une valeur parmi : {ModesRencontre.Virtuel}, {ModesRencontre.EnPersonne}.");
        if (!v.IsValid) return v.ToResult();

        // Le filtre par EquipeId garantit qu'on ne touche jamais au profil d'une autre équipe.
        var profil = await db.Profils.FirstOrDefaultAsync(p => p.Id == profilId && p.EquipeId == equipeId, ct);
        if (profil is null)
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Ressource introuvable", detail: "Profil introuvable pour cette équipe.");

        profil.Nom = request.Nom!.Trim();
        profil.DureeMinutes = request.DureeMinutes;
        profil.BufferAvantMinutes = request.BufferAvantMinutes;
        profil.BufferApresMinutes = request.BufferApresMinutes;
        profil.Actif = request.Actif;
        if (modes is { } m) profil.ModesPermis = m;
        await db.SaveChangesAsync(ct);

        return Results.Ok((await ProfilModels.LoadAsync(db, equipeId, profilId, ct)).Single());
    }
}
