using Creno.Api.Common.Auth;
using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Reservations;

/// <summary>
/// <c>DELETE /api/reservations/{id}</c> — annule un rendez-vous (événement Outlook supprimé, créneau libéré).
/// Le BFF du portail passe <c>clientReferenceExterne</c> : un client ne peut annuler que ses propres rendez-vous.
/// L'opération est idempotente (déjà annulé : 204).
/// </summary>
public sealed class AnnulerReservation : IEndpoint
{
    public void Map(IEndpointRouteBuilder app) =>
        app.MapDelete("/api/reservations/{id:guid}", HandleAsync)
            .RequireAuthorization(Policies.Booking)
            .WithTags("Réservation")
            .WithName("AnnulerReservation");

    private static async Task<IResult> HandleAsync(
        Guid id, string? clientReferenceExterne, CrenoDbContext db, ReservationCancelService canceller, CancellationToken ct)
    {
        var rdv = await db.RendezVous.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);

        // Même réponse pour « inexistant » et « appartient à un autre client » : on ne révèle pas l'existence.
        if (rdv is null || (clientReferenceExterne is not null && rdv.ClientReferenceExterne != clientReferenceExterne))
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Ressource introuvable", detail: "Réservation introuvable.");

        await canceller.CancelAsync(rdv, ct);
        return Results.NoContent();
    }
}
