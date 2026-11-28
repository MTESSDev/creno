namespace Creno.Api.Common.Graph;

/// <summary>
/// Accès à Microsoft Graph pour la réservation : disponibilités en lot (<c>getSchedule</c>)
/// et cycle de vie des événements Outlook/Teams des agents.
/// </summary>
public interface IGraphBookingService
{
    /// <summary>
    /// Retourne l'<c>AvailabilityView</c> de chaque agent pour [<paramref name="startUtc"/>, <paramref name="endUtc"/>),
    /// un caractère par tranche de <paramref name="intervalMinutes"/> minutes.
    /// Un agent absent du résultat, ou dont la vue est nulle, doit être traité comme entièrement occupé.
    /// </summary>
    /// <exception cref="GraphUnavailableException">Graph est injoignable ou refuse la requête.</exception>
    Task<IReadOnlyDictionary<string, AgentSchedule>> GetSchedulesAsync(
        IReadOnlyCollection<string> agentEmails,
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        int intervalMinutes,
        CancellationToken ct = default);

    /// <summary>Crée l'événement dans le calendrier de l'agent (avec lien Teams si la rencontre est virtuelle, sinon avec le lieu). Idempotent via <see cref="CreateGraphEvent.TransactionId"/>.</summary>
    /// <exception cref="GraphUnavailableException">La création a échoué.</exception>
    Task<GraphEventResult> CreateEventAsync(CreateGraphEvent request, CancellationToken ct = default);

    /// <summary>Supprime l'événement. Un événement déjà absent n'est pas une erreur.</summary>
    /// <exception cref="GraphUnavailableException">La suppression a échoué.</exception>
    Task DeleteEventAsync(string agentEmail, string eventId, CancellationToken ct = default);
}

/// <param name="Email">Courriel de l'agent (clé insensible à la casse).</param>
/// <param name="AvailabilityView">Vue Graph, ou <c>null</c> si Graph n'a pas pu la fournir.</param>
/// <param name="Error">Message d'erreur Graph pour cet agent, le cas échéant.</param>
public sealed record AgentSchedule(string Email, string? AvailabilityView, string? Error = null);

/// <param name="TransactionId">Identifiant d'idempotence (identifiant du rendez-vous au format « N »).</param>
/// <param name="Virtuel"><c>true</c> : réunion Teams ; <c>false</c> : rencontre en personne, sans lien Teams.</param>
/// <param name="Lieu">Adresse de la rencontre en personne (champ « Lieu » de l'événement Outlook).</param>
public sealed record CreateGraphEvent(
    string AgentEmail,
    string Subject,
    string? BodyText,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string TransactionId,
    bool Virtuel = true,
    string? Lieu = null);

public sealed record GraphEventResult(string EventId, string? TeamsJoinUrl);

public sealed class GraphUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
