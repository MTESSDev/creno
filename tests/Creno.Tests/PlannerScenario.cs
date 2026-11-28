using System.Globalization;
using Creno.Api.Common.Scheduling;

namespace Creno.Tests;

/// <summary>Scénario du planificateur décrit en YAML (types simples) puis converti en <see cref="PlanInput"/>.</summary>
public sealed class PlannerScenario
{
    public string RangeStart { get; set; } = "";
    public string RangeEnd { get; set; } = "";
    public string NotBefore { get; set; } = "2000-01-01T00:00:00Z";
    public int Granularity { get; set; } = 15;
    public List<string> OpenDays { get; set; } = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday"];
    /// <summary>Jours de fermeture (jours fériés) au format <c>2026-03-09</c> : aucun créneau ces jours-là.</summary>
    public List<string> Fermes { get; set; } = [];
    public ProfileDto Profile { get; set; } = new();
    public List<OfficeDto> Offices { get; set; } = [];
    public List<AgentDto> Agents { get; set; } = [];

    /// <summary>Plages occupées par agent : <c>agentId: ["2026-03-09T14:00:00Z/2026-03-09T15:00:00Z"]</c>.</summary>
    public Dictionary<int, List<string>> Busy { get; set; } = [];

    /// <summary>Rendez-vous confirmés : <c>"officeId@2026-03-09": 7</c>.</summary>
    public Dictionary<string, int> Confirmed { get; set; } = [];

    public PlanInput ToInput()
    {
        var offices = Offices.Select(o => new OfficeInfo(
            o.Id, o.Code, o.Code, TimeZones.Find(o.Tz), TimeOnly.Parse(o.Open, CultureInfo.InvariantCulture),
            TimeOnly.Parse(o.Close, CultureInfo.InvariantCulture), o.Actif, o.Cap, o.Seuil)).ToList();
        var agents = Agents.Select(a => new AgentInfo(a.Id, a.Office, $"agent{a.Id}@creno.example", a.Priorite)).ToList();
        var busy = Busy.ToDictionary(
            kv => kv.Key,
            kv => (IReadOnlyList<TimeRange>)[.. kv.Value.Select(ParseRange)]);
        var open = OpenDays.Select(Enum.Parse<DayOfWeek>).ToHashSet();

        return new PlanInput(
            offices, agents, busy,
            (officeId, day) => Confirmed.GetValueOrDefault($"{officeId}@{day:yyyy-MM-dd}"),
            new ProfileInfo(Profile.Duree, Profile.Avant, Profile.Apres),
            new TimeRange(Utc(RangeStart), Utc(RangeEnd)),
            Utc(NotBefore), Granularity, open,
            Fermes.Count == 0 ? null : jour => Fermes.Contains($"{jour:yyyy-MM-dd}"));
    }

    /// <summary>Résumé lisible d'un créneau : <c>heure UTC | bureau | débordement | agents libres</c>.</summary>
    public static string Describe(PlannedSlot s)
        => $"{s.Range.Start:yyyy-MM-ddTHH:mm:ssZ} {s.Office.Code} debordement={s.EstDebordement.ToString().ToLowerInvariant()} agents={string.Join(',', s.FreeAgents.Select(a => a.AgentId))}";

    public static DateTimeOffset Utc(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    private static TimeRange ParseRange(string value)
    {
        var parts = value.Split('/');
        return new TimeRange(Utc(parts[0]), Utc(parts[1]));
    }
}

public sealed class ProfileDto
{
    public int Duree { get; set; } = 30;
    public int Avant { get; set; }
    public int Apres { get; set; }
}

public sealed class OfficeDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Tz { get; set; } = "America/Toronto";
    public string Open { get; set; } = "08:30";
    public string Close { get; set; } = "16:30";
    public bool Actif { get; set; } = true;
    public int Cap { get; set; } = 10;
    public int Seuil { get; set; } = 85;
}

public sealed class AgentDto
{
    public int Id { get; set; }
    public int Office { get; set; }
    public int Priorite { get; set; } = 100;
}
