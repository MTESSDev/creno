using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Creno.Api.Common.Scheduling;
using Microsoft.Extensions.Options;

namespace Creno.Api.Common.Graph;

/// <summary>
/// Simulation locale de Graph, activable avec <c>Graph:UseFake=true</c> (aucun tenant requis).
/// Les événements créés sont conservés en mémoire et rendent l'agent occupé aux requêtes suivantes ;
/// en option, chaque agent reçoit un calendrier chargé et stable (dîner, réunions, absences) pour des données réalistes.
/// </summary>
public sealed class FakeGraphBookingService(IOptions<GraphOptions> options, ILogger<FakeGraphBookingService> logger) : IGraphBookingService
{
    private static readonly TimeZoneInfo Montreal = TimeZoneInfo.FindSystemTimeZoneById("America/Toronto");

    private readonly FakeGraphOptions _fake = options.Value.Fake;
    private readonly ConcurrentDictionary<string, FakeEvent> _events = new(); // clé : eventId
    private readonly ConcurrentDictionary<string, string> _byTransaction = new(); // transactionId -> eventId

    private sealed record FakeEvent(string Id, string AgentEmail, TimeRange Range);

    public Task<IReadOnlyDictionary<string, AgentSchedule>> GetSchedulesAsync(
        IReadOnlyCollection<string> agentEmails, DateTimeOffset startUtc, DateTimeOffset endUtc, int intervalMinutes, CancellationToken ct = default)
    {
        var result = new Dictionary<string, AgentSchedule>(StringComparer.OrdinalIgnoreCase);
        foreach (var email in agentEmails.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var busy = _events.Values.Where(e => e.AgentEmail.Equals(email, StringComparison.OrdinalIgnoreCase)).Select(e => e.Range).ToList();
            if (_fake.BlocsOccupesSimules) busy.AddRange(SimulatedBusy(email, startUtc, endUtc));
            result[email] = new AgentSchedule(email, AvailabilityView.Build(startUtc, endUtc, intervalMinutes, busy));
        }
        return Task.FromResult<IReadOnlyDictionary<string, AgentSchedule>>(result);
    }

    public Task<GraphEventResult> CreateEventAsync(CreateGraphEvent request, CancellationToken ct = default)
    {
        if (_fake.EchecCreationPourAgents.Contains(request.AgentEmail, StringComparer.OrdinalIgnoreCase))
            throw new GraphUnavailableException($"Échec simulé de la création pour {request.AgentEmail}.");

        // Idempotence : même TransactionId => même événement.
        var id = _byTransaction.GetOrAdd(request.TransactionId, _ => $"fake-{request.TransactionId}");
        _events[id] = new FakeEvent(id, request.AgentEmail, new TimeRange(request.StartUtc, request.EndUtc));
        logger.LogInformation("[Graph simulé] Événement {EventId} créé pour {Agent} ({Start:u}).", id, request.AgentEmail, request.StartUtc);
        return Task.FromResult(new GraphEventResult(id, request.Virtuel ? $"https://teams.fake.creno.example/join/{id}" : null));
    }

    public Task DeleteEventAsync(string agentEmail, string eventId, CancellationToken ct = default)
    {
        _events.TryRemove(eventId, out _);
        logger.LogInformation("[Graph simulé] Événement {EventId} supprimé.", eventId);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Calendrier simulé et stable d'un agent, jour par jour (heure de Québec) : dîner d'une heure vers midi, 2 à 4 réunions de 30 à 90 minutes,
    /// environ une journée sur huit d'absence (congé, formation) et une sur huit de demi-journée bloquée. Un agent n'est donc jamais « tout libre ».
    /// </summary>
    private static IEnumerable<TimeRange> SimulatedBusy(string email, DateTimeOffset startUtc, DateTimeOffset endUtc)
    {
        var firstDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(startUtc, Montreal).DateTime).AddDays(-1);
        var lastDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(endUtc, Montreal).DateTime).AddDays(1);
        for (var day = firstDay; day <= lastDay; day = day.AddDays(1))
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{email.ToLowerInvariant()}|{day:yyyy-MM-dd}"));

            var tirage = hash[0] % 100;
            if (tirage < 12) { yield return Local(day, new TimeOnly(0, 0), 24 * 60 - 1); continue; }           // absent toute la journée
            if (tirage < 24) yield return hash[1] % 2 == 0                                                     // demi-journée bloquée
                ? Local(day, new TimeOnly(8, 0), 270)
                : Local(day, new TimeOnly(12, 30), 270);

            yield return Local(day, new TimeOnly(11, 30).AddMinutes(hash[2] % 3 * 30), 60);                    // dîner entre 11 h 30 et 13 h 30

            var reunions = 2 + hash[3] % 3;
            for (var i = 0; i < reunions; i++)
                yield return Local(day, new TimeOnly(8, 30).AddMinutes(hash[4 + i] % 16 * 30), 30 + hash[10 + i] % 3 * 30);
        }
    }

    private static TimeRange Local(DateOnly day, TimeOnly time, int minutes)
    {
        var local = day.ToDateTime(time, DateTimeKind.Unspecified);
        if (Montreal.IsInvalidTime(local)) local = local.AddHours(1);
        var start = new DateTimeOffset(local, Montreal.GetUtcOffset(local)).ToUniversalTime();
        return new TimeRange(start, start.AddMinutes(minutes));
    }
}
