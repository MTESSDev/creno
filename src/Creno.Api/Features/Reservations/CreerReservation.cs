using Creno.Api.Common;
using Creno.Api.Common.Auth;
using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Creno.Api.Common.Graph;
using Creno.Api.Common.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Reservations;

/// <summary>
/// <c>POST /api/reservations</c> — réservation atomique :
/// choix du bureau et de l'agent → insertion « En cours » sous verrou d'agent → événement Outlook/Teams → « Confirmé ».
/// Si Graph échoue, le rendez-vous passe à « Annulé » et le créneau est libéré immédiatement.
/// </summary>
public sealed class CreerReservation : IEndpoint
{
    private const int MaxReplans = 3;

    public sealed record Request(
        string? EquipeCode, string? ProfilCode, string? BureauCode, DateTimeOffset? DebutUtc,
        string? ClientReferenceExterne, string? ClientNom, string? ClientCourriel, string? Mode = null);

    /// <param name="Adresse">Adresse du bureau, retournée seulement pour une rencontre en personne.</param>
    public sealed record BureauDto(int Id, string Code, string Nom, string FuseauHoraire, string? Adresse = null);

    /// <param name="Mode"><c>virtuel</c> (lien Teams) ou <c>enPersonne</c> (adresse du bureau assigné).</param>
    public sealed record Response(
        Guid BookingId, string Statut, string EquipeCode, string ProfilCode,
        DateTimeOffset DebutUtc, DateTimeOffset FinUtc,
        BureauDto BureauDemande, BureauDto BureauAssigne, bool EstDebordement,
        string Mode, string? TeamsJoinUrl, string? GraphEventId);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/api/reservations", HandleAsync)
            .RequireAuthorization(Policies.Booking)
            .WithTags("Réservation")
            .WithName("CreerReservation")
            .Produces<Response>(StatusCodes.Status201Created);

    private static async Task<IResult> HandleAsync(
        Request request, AvailabilityService availability, RendezVousStore store,
        IGraphBookingService graph, CrenoDbContext db, TimeProvider clock, ILogger<CreerReservation> logger, CancellationToken ct)
    {
        var v = new Validation()
            .Required(nameof(Request.EquipeCode), request.EquipeCode, 50)
            .Required(nameof(Request.ProfilCode), request.ProfilCode, 50)
            .Required(nameof(Request.BureauCode), request.BureauCode, 50)
            .Required(nameof(Request.ClientReferenceExterne), request.ClientReferenceExterne)
            .Required(nameof(Request.ClientNom), request.ClientNom)
            .Email(nameof(Request.ClientCourriel), request.ClientCourriel);
        if (!ModesRencontre.TryParse(request.Mode, ModeRencontre.Virtuel, out var requestedMode))
            v.Add(nameof(Request.Mode), $"Valeurs permises : {ModesRencontre.Virtuel}, {ModesRencontre.EnPersonne}.");
        ModeRencontre? mode = string.IsNullOrWhiteSpace(request.Mode) ? null : requestedMode;
        if (request.DebutUtc is null) v.Add(nameof(Request.DebutUtc), "Valeur obligatoire (date ISO 8601).");
        if (!v.IsValid) return v.ToResult();

        var start = request.DebutUtc!.Value.ToUniversalTime();
        var excluded = new HashSet<int>();
        var bookingId = Guid.NewGuid();
        RendezVous? rdv = null;
        BookingPlan? plan = null;
        PlannedSlot? slot = null;

        // Choix du bureau + de l'agent. En cas de course perdue sur un agent, on exclut cet agent et on recalcule
        // (le bureau suivant du débordement peut alors être retenu).
        for (var replan = 0; replan < MaxReplans && rdv is null; replan++)
        {
            plan = await availability.PlanSlotAsync(
                request.EquipeCode!, request.ProfilCode!, request.BureauCode!, start, mode, excluded, ct);
            slot = plan.Slots.FirstOrDefault(s => s.Range.Start == start)
                ?? throw DomainProblemException.Conflict("Ce créneau n'est plus disponible.");

            foreach (var agent in await availability.RankAgentsAsync(slot, ct))
            {
                var candidate = new RendezVous
                {
                    Id = bookingId,
                    EquipeId = plan.Equipe.Id,
                    ProfilId = plan.Profil.Id,
                    BureauDemandeId = plan.BureauDemande.Id,
                    BureauAssigneId = slot.Office.BureauId,
                    AgentId = agent.AgentId,
                    EstDebordement = slot.EstDebordement,
                    Mode = plan.Mode,
                    DebutUtc = slot.Range.Start,
                    FinUtc = slot.Range.End,
                    ClientReferenceExterne = request.ClientReferenceExterne!.Trim(),
                    ClientNom = request.ClientNom!.Trim(),
                    ClientCourriel = request.ClientCourriel!.Trim(),
                    Statut = StatutRendezVous.EnCours,
                    DateCreationUtc = clock.GetUtcNow(),
                };
                if (await store.TryInsertAsync(candidate, ct) == InsertOutcome.Inserted)
                {
                    rdv = candidate;
                    break;
                }
                excluded.Add(agent.AgentId); // pris entre-temps : agent suivant
            }
        }
        if (rdv is null || plan is null || slot is null)
            throw DomainProblemException.Conflict("Ce créneau vient d'être réservé. Veuillez en choisir un autre.");

        // Outlook / Teams. Échec => rollback SQL pour libérer le créneau tout de suite.
        var enPersonne = plan.Mode == ModeRencontre.EnPersonne;
        var lieu = enPersonne ? await db.Bureaux.AsNoTracking().Where(b => b.Id == rdv.BureauAssigneId).Select(b => b.Adresse).FirstAsync(ct) : null;
        var agentEmail = await db.Agents.AsNoTracking().Where(a => a.Id == rdv.AgentId).Select(a => a.EntraUserId).FirstAsync(ct);
        GraphEventResult created;
        try
        {
            created = await graph.CreateEventAsync(new CreateGraphEvent(
                agentEmail,
                Subject: $"{plan.Profil.Nom} — {rdv.ClientNom}",
                BodyText: $"Rendez-vous {(enPersonne ? "en personne" : "virtuel (Teams)")} réservé via Créno.\nClient : {rdv.ClientNom} ({rdv.ClientCourriel})\nRéférence : {rdv.ClientReferenceExterne}",
                rdv.DebutUtc, rdv.FinUtc,
                TransactionId: rdv.Id.ToString("N"),
                Virtuel: !enPersonne, Lieu: lieu), ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Création Graph échouée pour {BookingId} : annulation du rendez-vous.", rdv.Id);
            await store.CancelAsync(rdv.Id, CancellationToken.None);
            throw;
        }

        if (await store.ConfirmAsync(rdv.Id, created.EventId, created.TeamsJoinUrl, CancellationToken.None) == 0)
        {
            // Annulé pendant le traitement : on retire l'événement qu'on vient de créer.
            await graph.DeleteEventAsync(agentEmail, created.EventId, CancellationToken.None);
            throw DomainProblemException.Conflict("La réservation a été annulée pendant son traitement.");
        }

        // En personne, le bureau assigné est toujours le bureau demandé (aucun débordement) : son adresse est celle du rendez-vous.
        var demande = new BureauDto(plan.BureauDemande.Id, plan.BureauDemande.Code, plan.BureauDemande.Nom, plan.BureauDemande.FuseauHoraire, lieu);
        var assigne = new BureauDto(slot.Office.BureauId, slot.Office.Code, slot.Office.Nom, slot.Office.TimeZone.Id, lieu);
        var response = new Response(
            rdv.Id, nameof(StatutRendezVous.Confirme), plan.Equipe.Code, plan.Profil.Code,
            rdv.DebutUtc, rdv.FinUtc, demande, assigne, rdv.EstDebordement,
            ModesRencontre.Texte(plan.Mode), created.TeamsJoinUrl, created.EventId);
        return Results.Created($"/api/reservations/{rdv.Id}", response);
    }
}
