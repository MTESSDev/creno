using Creno.Api.Common.Graph;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Common.Data;

/// <summary>
/// Annulation d'un rendez-vous, partagée par l'API de réservation et le dashboard :
/// supprime l'événement Outlook (si créé) puis libère le créneau en SQL.
/// </summary>
public sealed class ReservationCancelService(CrenoDbContext db, IGraphBookingService graph, RendezVousStore store)
{
    /// <returns><c>false</c> si le rendez-vous était déjà annulé (opération idempotente).</returns>
    public async Task<bool> CancelAsync(RendezVous rdv, CancellationToken ct = default)
    {
        if (rdv.Statut == StatutRendezVous.Annule) return false;

        if (rdv.GraphEventId is not null)
        {
            var agentEmail = await db.Agents.AsNoTracking().Where(a => a.Id == rdv.AgentId).Select(a => a.EntraUserId).FirstAsync(ct);
            // Si Graph échoue, on n'annule pas en SQL : l'événement et le créneau restent cohérents.
            await graph.DeleteEventAsync(agentEmail, rdv.GraphEventId, ct);
        }

        await store.CancelAsync(rdv.Id, ct);
        return true;
    }
}
