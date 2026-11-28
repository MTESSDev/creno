using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Creno.Api.Common.Scheduling;
using Microsoft.Extensions.Options;

namespace Creno.Api.Common.Graph;

/// <summary>
/// Simulation locale de Graph, activable avec <c>Graph:UseFake=true</c> (aucun tenant requis).
/// Les événements créés sont conservés en mémoire et rendent l'agent occupé aux requêtes suivantes ;
/// en option, chaque agent reçoit des blocs occupés stables (dîner + une réunion par jour) pour des données réalistes.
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
        return Task.FromResult(new GraphEventResult(id, $"https://teams.fake.creno.example/join/{id}"));
    }

    public Task DeleteEventAsync(string agentEmail, string eventId, CancellationToken ct = default)
    {
        _events.TryRemove(eventId, out _);
        logger.LogInformation("[Graph simulé] Événement {EventId} supprimé.", eventId);
        return Task.CompletedTask;
    }

    /// <summary>Dîner de 12 h à 13 h (heure de Québec) + une réunion d'une heure par jour ouvrable, une fois sur deux.</summary>
    private static IEnumerable<TimeRange> SimulatedBusy(string email, DateTimeOffset startUtc, DateTimeOffset endUtc)
    {
        var firstDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(startUtc, Montreal).DateTime).AddDays(-1);
        var lastDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(endUtc, Montreal).DateTime).AddDays(1);
        for (var day = firstDay; day <= lastDay; day = day.AddDays(1))
        {
            yield return Local(day, new TimeOnly(12, 0), 60);

            var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{email.ToLowerInvariant()}|{day:yyyy-MM-dd}"));
            if (hash[0] % 2 == 0) continue;
            yield return Local(day, new TimeOnly(9 + hash[1] % 7, hash[2] % 2 == 0 ? 0 : 30), 60);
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
