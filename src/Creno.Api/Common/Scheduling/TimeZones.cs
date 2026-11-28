using System.Collections.Concurrent;

namespace Creno.Api.Common.Scheduling;

/// <summary>Conversions fuseau du bureau <-> UTC (le stockage reste 100 % UTC, le fuseau ne sert qu'aux heures d'ouverture et à l'affichage).</summary>
public static class TimeZones
{
    private static readonly ConcurrentDictionary<string, TimeZoneInfo> Cache = new();

    /// <summary>Résout un identifiant IANA (<c>America/Toronto</c>) ou Windows.</summary>
    public static TimeZoneInfo Find(string id) => Cache.GetOrAdd(id, TimeZoneInfo.FindSystemTimeZoneById);

    /// <summary>Jour civil local d'un instant.</summary>
    public static DateOnly LocalDay(DateTimeOffset instant, TimeZoneInfo tz)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, tz).DateTime);

    /// <summary>
    /// Instant UTC d'une heure murale locale. Heure inexistante (saut du printemps) : décalée d'une heure vers l'avant.
    /// Heure ambiguë (retour de l'automne) : première occurrence, c'est-à-dire l'heure d'été.
    /// </summary>
    public static DateTimeOffset LocalToUtc(DateOnly day, TimeOnly time, TimeZoneInfo tz)
    {
        var local = day.ToDateTime(time, DateTimeKind.Unspecified);
        if (tz.IsInvalidTime(local)) local = local.AddHours(1);

        var offset = tz.IsAmbiguousTime(local)
            ? tz.GetAmbiguousTimeOffsets(local).Max() // décalage le plus grand = heure d'été (première occurrence)
            : tz.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    /// <summary>Lundi de la semaine locale contenant <paramref name="day"/>.</summary>
    public static DateOnly StartOfWeek(DateOnly day)
    {
        var diff = ((int)day.DayOfWeek + 6) % 7; // lundi = 0
        return day.AddDays(-diff);
    }

    /// <summary>Arrondit vers le bas sur une grille de <paramref name="minutes"/> minutes (en UTC).</summary>
    public static DateTimeOffset FloorToGrid(DateTimeOffset value, int minutes)
    {
        var ticks = TimeSpan.FromMinutes(minutes).Ticks;
        return new DateTimeOffset(value.UtcTicks - value.UtcTicks % ticks, TimeSpan.Zero);
    }

    /// <summary>Arrondit vers le haut sur une grille de <paramref name="minutes"/> minutes (en UTC).</summary>
    public static DateTimeOffset CeilingToGrid(DateTimeOffset value, int minutes)
    {
        var floor = FloorToGrid(value, minutes);
        return floor == value.ToUniversalTime() ? floor : floor.AddMinutes(minutes);
    }
}
