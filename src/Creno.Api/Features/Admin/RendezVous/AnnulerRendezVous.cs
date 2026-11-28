using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.RendezVousAdmin;

/// <summary>
/// <c>DELETE /api/admin/equipes/{equipeId}/rendez-vous/{id}</c> — annulation d'un rendez-vous de l'équipe depuis le dashboard
/// (gestionnaire). Un rendez-vous d'une autre équipe répond 404, même pour un agent partagé.
/// </summary>
public sealed class AnnulerRendezVous : IEndpoint
{
    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: true)
            .MapDelete("/rendez-vous/{id:guid}", HandleAsync)
            .WithName("AnnulerRendezVousAdmin");

    private static async Task<IResult> HandleAsync(int equipeId, Guid id, CrenoDbContext db, ReservationCancelService canceller, CancellationToken ct)
    {
        var rdv = await db.RendezVous.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.EquipeId == equipeId, ct);
        if (rdv is null)
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Ressource introuvable", detail: "Rendez-vous introuvable pour cette équipe.");

        await canceller.CancelAsync(rdv, ct);
        return Results.NoContent();
    }
}
