namespace Creno.Api.Common.Scheduling;

public sealed class BookingOptions
{
    public const string Section = "Booking";

    /// <summary>Pas entre deux heures de début proposées (et résolution de l'AvailabilityView Graph).</summary>
    public int GranulariteMinutes { get; set; } = 15;

    /// <summary>Délai minimal entre maintenant et le début d'un rendez-vous.</summary>
    public int DelaiMinimumMinutes { get; set; } = 60;

    /// <summary>Fuseau d'affichage par défaut (semaine du tableau de bord).</summary>
    public string FuseauParDefaut { get; set; } = "America/Toronto";

    /// <summary>Étendue maximale d'une recherche de disponibilités.</summary>
    public int MaxJoursRecherche { get; set; } = 31;

    /// <summary>Jours où les bureaux prennent des rendez-vous (les heures d'ouverture ne portent pas de jours).</summary>
    public List<DayOfWeek> JoursOuvrables { get; set; } =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
}
