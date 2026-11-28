using System.Net;
using Microsoft.Extensions.Options;
using Microsoft.Graph;
using Microsoft.Graph.Models;
using Microsoft.Graph.Models.ODataErrors;
using Microsoft.Graph.Users.Item.Calendar.GetSchedule;

namespace Creno.Api.Common.Graph;

/// <summary>Implémentation Microsoft Graph v5 (Client Credentials, permissions d'application Calendars.ReadWrite).</summary>
public sealed class GraphBookingService : IGraphBookingService
{
    private readonly GraphServiceClient _graph;
    private readonly GraphOptions _options;
    private readonly ILogger<GraphBookingService> _logger;
    private readonly SemaphoreSlim _gate;

    public GraphBookingService(GraphServiceClient graph, IOptions<GraphOptions> options, ILogger<GraphBookingService> logger)
    {
        _graph = graph;
        _options = options.Value;
        _logger = logger;
        _gate = new SemaphoreSlim(Math.Max(1, _options.MaxParallelBatches)); // SemaphoreSlim(3) par défaut
    }

    public async Task<IReadOnlyDictionary<string, AgentSchedule>> GetSchedulesAsync(
        IReadOnlyCollection<string> agentEmails, DateTimeOffset startUtc, DateTimeOffset endUtc, int intervalMinutes, CancellationToken ct = default)
    {
        var result = new Dictionary<string, AgentSchedule>(StringComparer.OrdinalIgnoreCase);
        var distinct = agentEmails.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (distinct.Length == 0) return result;

        var batchSize = Math.Clamp(_options.MaxBatchSize, 1, 20);
        var batches = distinct.Chunk(batchSize).Select(batch => GetBatchAsync(batch, startUtc, endUtc, intervalMinutes, ct)).ToArray();

        foreach (var batch in await Task.WhenAll(batches))
            foreach (var schedule in batch)
                result[schedule.Email] = schedule;
        return result;
    }

    private async Task<IReadOnlyList<AgentSchedule>> GetBatchAsync(
        string[] emails, DateTimeOffset startUtc, DateTimeOffset endUtc, int intervalMinutes, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var body = new GetSchedulePostRequestBody
            {
                Schedules = [.. emails],
                StartTime = new DateTimeTimeZone { DateTime = Format(startUtc), TimeZone = "UTC" },
                EndTime = new DateTimeTimeZone { DateTime = Format(endUtc), TimeZone = "UTC" },
                AvailabilityViewInterval = intervalMinutes,
            };

            var response = await _graph.Users[_options.AnchorUser].Calendar.GetSchedule.PostAsGetSchedulePostResponseAsync(
                body,
                config => config.Headers.Add("Prefer", "outlook.timezone=\"UTC\""),
                ct);

            var byEmail = (response?.Value ?? [])
                .Where(s => s.ScheduleId is not null)
                .ToDictionary(s => s.ScheduleId!, StringComparer.OrdinalIgnoreCase);

            return [.. emails.Select(email =>
            {
                if (!byEmail.TryGetValue(email, out var info))
                    return new AgentSchedule(email, null, "Absent de la réponse getSchedule.");
                if (info.Error is not null)
                    return new AgentSchedule(email, null, info.Error.Message ?? info.Error.ResponseCode);
                return new AgentSchedule(email, info.AvailabilityView);
            })];
        }
        catch (ODataError ex)
        {
            _logger.LogError(ex, "getSchedule a échoué ({Status}) : {Message}", ex.ResponseStatusCode, ex.Error?.Message);
            throw new GraphUnavailableException($"getSchedule a échoué ({ex.ResponseStatusCode}).", ex);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<GraphEventResult> CreateEventAsync(CreateGraphEvent request, CancellationToken ct = default)
    {
        var evt = new Event
        {
            Subject = request.Subject,
            Body = request.BodyText is null ? null : new ItemBody { ContentType = BodyType.Text, Content = request.BodyText },
            Start = new DateTimeTimeZone { DateTime = Format(request.StartUtc), TimeZone = "UTC" },
            End = new DateTimeTimeZone { DateTime = Format(request.EndUtc), TimeZone = "UTC" },
            ShowAs = FreeBusyStatus.Busy,
            IsOnlineMeeting = request.Virtuel,
            OnlineMeetingProvider = request.Virtuel ? OnlineMeetingProviderType.TeamsForBusiness : null,
            Location = request.Virtuel || string.IsNullOrWhiteSpace(request.Lieu) ? null : new Location { DisplayName = request.Lieu },
            TransactionId = request.TransactionId, // idempotence : un rejeu ne crée pas un second événement
        };

        try
        {
            var created = await _graph.Users[request.AgentEmail].Events.PostAsync(
                evt,
                config => config.Headers.Add("Prefer", "outlook.timezone=\"UTC\""),
                ct);

            if (created?.Id is null)
                throw new GraphUnavailableException("Graph n'a retourné aucun identifiant d'événement.");
            return new GraphEventResult(created.Id, created.OnlineMeeting?.JoinUrl);
        }
        catch (ODataError ex)
        {
            _logger.LogError(ex, "Création d'événement refusée ({Status}) : {Message}", ex.ResponseStatusCode, ex.Error?.Message);
            throw new GraphUnavailableException($"La création de l'événement a échoué ({ex.ResponseStatusCode}).", ex);
        }
    }

    public async Task DeleteEventAsync(string agentEmail, string eventId, CancellationToken ct = default)
    {
        try
        {
            await _graph.Users[agentEmail].Events[eventId].DeleteAsync(cancellationToken: ct);
        }
        catch (ODataError ex) when (ex.ResponseStatusCode == (int)HttpStatusCode.NotFound)
        {
            // Déjà supprimé : l'état voulu est atteint.
        }
        catch (ODataError ex)
        {
            _logger.LogError(ex, "Suppression d'événement refusée ({Status}) : {Message}", ex.ResponseStatusCode, ex.Error?.Message);
            throw new GraphUnavailableException($"La suppression de l'événement a échoué ({ex.ResponseStatusCode}).", ex);
        }
    }

    private static string Format(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss");
}
