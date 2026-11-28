namespace Creno.Api.Common.Scheduling;

public sealed class BookingOptions
{
    public const string Section = "Booking";

    /// <summary>Pas entre deux heures de début proposées (et résolution de l'AvailabilityView Graph).</summary>
    public int GranulariteMinutes { get; set; } = 30;

    /// <summary>Délai minimal entre maintenant et le début d'un rendez-vous.</summary>
    public int DelaiMinimumMinutes { get; set; } = 1440;

    /// <summary>Fuseau d'affichage par défaut (semaine du tableau de bord).</summary>
    public string FuseauParDefaut { get; set; } = "America/Toronto";

    /// <summary>Étendue maximale d'une recherche de disponibilités.</summary>
    public int MaxJoursRecherche { get; set; } = 31;

    /// <summary>Aucun rendez-vous les 13 jours fériés de la fonction publique québécoise (voir <see cref="JoursFeriesQuebec"/>).</summary>
    public bool ExclureJoursFeriesQuebec { get; set; } = true;

    /// <summary>Autres jours de fermeture (fermeture exceptionnelle, congé déplacé par une convention) : dates au format <c>2026-12-23</c>.</summary>
    public List<DateOnly> JoursFermesSupplementaires { get; set; } = [];

    /// <summary>Vrai si les bureaux sont fermés ce jour-là (jour férié ou fermeture exceptionnelle).</summary>
    public bool EstJourFerme(DateOnly jour) =>
        (ExclureJoursFeriesQuebec && JoursFeriesQuebec.Est(jour)) || JoursFermesSupplementaires.Contains(jour);

    /// <summary>Jours où les bureaux prennent des rendez-vous (les heures d'ouverture ne portent pas de jours).</summary>
    public List<DayOfWeek> JoursOuvrables { get; set; } =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
}
