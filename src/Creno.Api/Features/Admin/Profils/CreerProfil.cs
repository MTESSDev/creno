using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Creno.Api.Common.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Profils;

/// <summary><c>POST /api/admin/equipes/{equipeId}/profils</c> — crée un profil de l'équipe (gestionnaire).</summary>
public sealed class CreerProfil : IEndpoint
{
    /// <param name="Modes">Modes de rencontre offerts : <c>virtuel</c>, <c>enPersonne</c> ou les deux ; absent : virtuel.</param>
    public sealed record Request(
        string? Code, string? Nom, int DureeMinutes, int BufferAvantMinutes, int BufferApresMinutes, bool? Actif, IReadOnlyList<string>? Modes = null);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: true)
            .MapPost("/profils", HandleAsync)
            .WithName("CreerProfil");

    private static async Task<IResult> HandleAsync(int equipeId, Request request, CrenoDbContext db, CancellationToken ct)
    {
        var v = ProfilValidation.Validate(request.Nom, request.DureeMinutes, request.BufferAvantMinutes, request.BufferApresMinutes)
            .Code(nameof(Request.Code), request.Code);
        ModeRencontre? modes = ModesRencontre.VersMasque(request.Modes);
        if (request.Modes is not null && modes is null)
            v.Add(nameof(Request.Modes), $"Au moins une valeur parmi : {ModesRencontre.Virtuel}, {ModesRencontre.EnPersonne}.");
        if (!v.IsValid) return v.ToResult();

        if (await db.Profils.AnyAsync(p => p.EquipeId == equipeId && p.Code == request.Code, ct))
            return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Conflit", detail: $"Le code « {request.Code} » existe déjà dans cette équipe.");

        var profil = new Profil
        {
            EquipeId = equipeId,
            Code = request.Code!,
            Nom = request.Nom!.Trim(),
            DureeMinutes = request.DureeMinutes,
            BufferAvantMinutes = request.BufferAvantMinutes,
            BufferApresMinutes = request.BufferApresMinutes,
            ModesPermis = modes ?? ModeRencontre.Virtuel,
            Actif = request.Actif ?? true,
        };
        db.Profils.Add(profil);
        await db.SaveChangesAsync(ct);

        var created = (await ProfilModels.LoadAsync(db, equipeId, profil.Id, ct)).Single();
        return Results.Created($"/api/admin/equipes/{equipeId}/profils/{profil.Id}", created);
    }
}

public static class ProfilValidation
{
    public static Validation Validate(string? nom, int duree, int avant, int apres) => new Validation()
        .Required("Nom", nom)
        .Range("DureeMinutes", duree, 5, 480)
        .Range("BufferAvantMinutes", avant, 0, 120)
        .Range("BufferApresMinutes", apres, 0, 120);
}
