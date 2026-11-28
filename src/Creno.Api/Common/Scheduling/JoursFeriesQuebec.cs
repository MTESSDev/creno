using System.Collections.Concurrent;

namespace Creno.Api.Common.Scheduling;

/// <summary>
/// Les 13 jours fériés et chômés de la fonction publique québécoise
/// (<see href="https://www.quebec.ca/gouvernement/travailler-gouvernement/remuneration-avantages-sociaux/conditions-travail/jours-feries">Québec.ca</see>),
/// avec le report des jours qui tombent une fin de semaine. Les bureaux ne reçoivent personne ces jours-là : aucun créneau n'est proposé.
/// Fonction pure (aucune configuration, aucun accès externe).
/// </summary>
/// <remarks>
/// <para>
/// <b>Report d'un jour férié qui tombe un samedi ou un dimanche.</b> La liste officielle des dates réelles (convention collective du personnel
/// professionnel, Conseil du trésor, art. 4-4.01, 2023-2028 ; le ministère des Ressources naturelles et des Forêts publie les mêmes dates) donne :
/// </para>
/// <list type="bullet">
/// <item>24 juin 2023 (samedi) → vendredi 23 juin ; 1er juillet 2023 (samedi) → vendredi 30 juin ;</item>
/// <item>24 décembre 2023 (dimanche) → vendredi 22 décembre ; 31 décembre 2023 (dimanche) → vendredi 29 décembre ;</item>
/// <item>26 décembre 2026 (samedi) → lundi 28 décembre ; 2 janvier 2027 (samedi) → lundi 4 janvier ;</item>
/// <item>25 décembre 2027 (samedi) → lundi 27 ; 26 décembre 2027 (dimanche) → mardi 28 ;</item>
/// <item>1er janvier 2028 (samedi) → lundi 3 janvier ; 2 janvier 2028 (dimanche) → mardi 4 janvier.</item>
/// </list>
/// <para>
/// Règle appliquée, qui reproduit chacune de ces dates : le jour férié qui tombe un <b>samedi</b> est remis au <b>vendredi précédent</b> ;
/// celui qui tombe un <b>dimanche</b> est remis au <b>lundi suivant</b>. Quand cette date est déjà un jour férié (grappe Noël – jour de l'An, où
/// les congés se suivent), on essaie l'autre côté de la fin de semaine (dimanche : le vendredi précédent), puis le prochain jour ouvrable libre.
/// Le cas d'un dimanche dont le vendredi <i>et</i> le lundi sont libres (ex. un 24 juin ou un 1er juillet dimanche) n'apparaît pas dans la
/// liste officielle consultée : le lundi est retenu, selon l'usage.
/// </para>
/// <para>
/// Québec.ca précise que les conditions de travail prévalent : pour une autre règle, ajouter des dates avec
/// <c>Booking:JoursFermesSupplementaires</c> ou désactiver la liste avec <c>Booking:ExclureJoursFeriesQuebec</c>.
/// </para>
/// </remarks>
public static class JoursFeriesQuebec
{
    private static readonly ConcurrentDictionary<int, IReadOnlyList<(DateOnly Date, string Nom)>> Cache = new();

    /// <summary>
    /// Les 13 jours fériés de l'année <paramref name="annee"/> avec leur date <b>réelle</b> (après report), triés par date.
    /// Un report peut sortir de l'année (ex. un 1er janvier dimanche est remis au vendredi 30 décembre précédent).
    /// </summary>
    public static IReadOnlyList<(DateOnly Date, string Nom)> Annee(int annee) => Cache.GetOrAdd(annee, Calculer);

    /// <summary>Vrai si les bureaux sont fermés ce jour-là (jour férié réel, report compris).</summary>
    public static bool Est(DateOnly jour)
        => Annee(jour.Year - 1).Any(f => f.Date == jour) || Annee(jour.Year).Any(f => f.Date == jour) || Annee(jour.Year + 1).Any(f => f.Date == jour);

    /// <summary>Nom du jour férié, ou <c>null</c> si le jour n'est pas férié.</summary>
    public static string? Nom(DateOnly jour)
        => new[] { jour.Year - 1, jour.Year, jour.Year + 1 }.SelectMany(Annee).Where(f => f.Date == jour).Select(f => f.Nom).FirstOrDefault();

    private static IReadOnlyList<(DateOnly Date, string Nom)> Calculer(int annee)
    {
        // Fenêtre de trois ans : les reports de la grappe Noël – jour de l'An dépendent des congés de l'année voisine.
        var nominaux = Nominaux(annee - 1).Concat(Nominaux(annee)).Concat(Nominaux(annee + 1)).OrderBy(f => f.Date).ToList();

        // Les jours fériés en semaine ne bougent pas et occupent leur date : un report ne peut pas y atterrir.
        var occupes = nominaux.Where(f => !FinDeSemaine(f.Date)).Select(f => f.Date).ToHashSet();

        var resultat = new List<(DateOnly Date, string Nom)>();
        foreach (var f in nominaux)
        {
            var reel = FinDeSemaine(f.Date) ? Reporter(f.Date, occupes) : f.Date;
            occupes.Add(reel);
            if (f.Date.Year == annee) resultat.Add((reel, f.Nom));
        }
        return [.. resultat.OrderBy(f => f.Date)];
    }

    /// <summary>Samedi : vendredi précédent. Dimanche : lundi suivant. Si cette date est prise : vendredi précédent (dimanche), puis prochain jour ouvrable libre.</summary>
    private static DateOnly Reporter(DateOnly jour, HashSet<DateOnly> occupes)
    {
        var vendrediPrecedent = jour.AddDays(jour.DayOfWeek == DayOfWeek.Saturday ? -1 : -2);
        var lundiSuivant = jour.AddDays(jour.DayOfWeek == DayOfWeek.Saturday ? 2 : 1);

        DateOnly[] preferes = jour.DayOfWeek == DayOfWeek.Saturday ? [vendrediPrecedent] : [lundiSuivant, vendrediPrecedent];
        foreach (var candidat in preferes)
            if (!occupes.Contains(candidat)) return candidat;

        var suivant = lundiSuivant;
        while (FinDeSemaine(suivant) || occupes.Contains(suivant)) suivant = suivant.AddDays(1);
        return suivant;
    }

    private static bool FinDeSemaine(DateOnly jour) => jour.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    /// <summary>Dates du calendrier, avant tout report.</summary>
    private static IEnumerable<(DateOnly Date, string Nom)> Nominaux(int annee)
    {
        var paques = Paques(annee);
        return
        [
            (new DateOnly(annee, 1, 1), "Jour de l'An"),
            (new DateOnly(annee, 1, 2), "Lendemain du jour de l'An"),
            (paques.AddDays(-2), "Vendredi saint"),
            (paques.AddDays(1), "Lundi de Pâques"),
            (LundiAvant(new DateOnly(annee, 5, 25)), "Journée nationale des Patriotes"),
            (new DateOnly(annee, 6, 24), "Fête nationale du Québec"),
            (new DateOnly(annee, 7, 1), "Fête du Canada"),
            (NiemeLundi(annee, 9, 1), "Fête du Travail"),
            (NiemeLundi(annee, 10, 2), "Action de grâce"),
            (new DateOnly(annee, 12, 24), "Veille de Noël"),
            (new DateOnly(annee, 12, 25), "Noël"),
            (new DateOnly(annee, 12, 26), "Lendemain de Noël"),
            (new DateOnly(annee, 12, 31), "Veille du jour de l'An"),
        ];
    }

    /// <summary>Dimanche de Pâques (calendrier grégorien, algorithme de Meeus/Jones/Butcher).</summary>
    public static DateOnly Paques(int annee)
    {
        var a = annee % 19;
        var b = annee / 100;
        var c = annee % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = (19 * a + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + 2 * e + 2 * i - h - k) % 7;
        var m = (a + 11 * h + 22 * l) / 451;
        var mois = (h + l - 7 * m + 114) / 31;
        var jour = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(annee, mois, jour);
    }

    /// <summary>Lundi qui précède strictement la date donnée (ex. « le lundi qui précède le 25 mai »).</summary>
    private static DateOnly LundiAvant(DateOnly date)
    {
        var jour = date.AddDays(-1);
        while (jour.DayOfWeek != DayOfWeek.Monday) jour = jour.AddDays(-1);
        return jour;
    }

    private static DateOnly NiemeLundi(int annee, int mois, int n)
    {
        var jour = new DateOnly(annee, mois, 1);
        while (jour.DayOfWeek != DayOfWeek.Monday) jour = jour.AddDays(1);
        return jour.AddDays(7 * (n - 1));
    }
}
