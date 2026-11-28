using System.Text;

namespace Creno.Api.Common.Scheduling;

/// <summary>
/// Lecture et écriture de la chaîne <c>AvailabilityView</c> de Microsoft Graph (<c>getSchedule</c>).
/// Chaque caractère couvre <c>intervalMinutes</c> à partir de l'heure de début demandée :
/// <c>0</c> = libre, <c>1</c> = provisoire, <c>2</c> = occupé, <c>3</c> = absent du bureau, <c>4</c> = travaille ailleurs.
/// Seul <c>0</c> est considéré comme libre : tout autre caractère (ou caractère inconnu) bloque le créneau.
/// </summary>
public static class AvailabilityView
{
    public const char Free = '0';
    public const char Busy = '2';

    /// <summary>Plages occupées (tout caractère différent de <c>0</c>), fusionnées quand elles sont contiguës.</summary>
    public static IReadOnlyList<TimeRange> ParseBusy(string? view, DateTimeOffset startUtc, int intervalMinutes)
    {
        if (intervalMinutes <= 0) throw new ArgumentOutOfRangeException(nameof(intervalMinutes));
        var result = new List<TimeRange>();
        if (string.IsNullOrEmpty(view)) return result;

        var step = TimeSpan.FromMinutes(intervalMinutes);
        DateTimeOffset? runStart = null;
        for (var i = 0; i < view.Length; i++)
        {
            var busy = view[i] != Free;
            if (busy && runStart is null) runStart = startUtc + step * i;
            else if (!busy && runStart is not null)
            {
                result.Add(new TimeRange(runStart.Value, startUtc + step * i));
                runStart = null;
            }
        }
        if (runStart is not null) result.Add(new TimeRange(runStart.Value, startUtc + step * view.Length));
        return result;
    }

    /// <summary>Plages libres (caractère <c>0</c>), fusionnées quand elles sont contiguës.</summary>
    public static IReadOnlyList<TimeRange> ParseFree(string? view, DateTimeOffset startUtc, int intervalMinutes)
    {
        if (intervalMinutes <= 0) throw new ArgumentOutOfRangeException(nameof(intervalMinutes));
        var result = new List<TimeRange>();
        if (string.IsNullOrEmpty(view)) return result;

        var step = TimeSpan.FromMinutes(intervalMinutes);
        DateTimeOffset? runStart = null;
        for (var i = 0; i < view.Length; i++)
        {
            var free = view[i] == Free;
            if (free && runStart is null) runStart = startUtc + step * i;
            else if (!free && runStart is not null)
            {
                result.Add(new TimeRange(runStart.Value, startUtc + step * i));
                runStart = null;
            }
        }
        if (runStart is not null) result.Add(new TimeRange(runStart.Value, startUtc + step * view.Length));
        return result;
    }

    /// <summary>Construit une vue à partir de plages occupées (sert au service Graph simulé et aux tests).</summary>
    public static string Build(DateTimeOffset startUtc, DateTimeOffset endUtc, int intervalMinutes, IEnumerable<TimeRange> busy)
    {
        if (intervalMinutes <= 0) throw new ArgumentOutOfRangeException(nameof(intervalMinutes));
        var step = TimeSpan.FromMinutes(intervalMinutes);
        var count = (int)Math.Ceiling((endUtc - startUtc) / step);
        var busyList = busy as IReadOnlyList<TimeRange> ?? busy.ToList();
        var sb = new StringBuilder(count);
        for (var i = 0; i < count; i++)
        {
            var cell = new TimeRange(startUtc + step * i, startUtc + step * (i + 1));
            sb.Append(busyList.Any(b => b.Overlaps(cell)) ? Busy : Free);
        }
        return sb.ToString();
    }

    /// <summary>Nombre de caractères attendus pour la plage demandée.</summary>
    public static int ExpectedLength(DateTimeOffset startUtc, DateTimeOffset endUtc, int intervalMinutes)
        => (int)Math.Ceiling((endUtc - startUtc) / TimeSpan.FromMinutes(intervalMinutes));
}
