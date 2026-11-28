namespace Creno.Api.Common.Scheduling;

/// <summary>
/// Les 13 jours fériés et chômés de la fonction publique québécoise, tels que listés sur
/// <see href="https://www.quebec.ca/gouvernement/travailler-gouvernement/remuneration-avantages-sociaux/conditions-travail/jours-feries">Québec.ca</see>.
/// Les bureaux ne reçoivent personne ces jours-là : aucun créneau n'est proposé. Fonction pure (aucune configuration, aucun accès externe).
/// </summary>
/// <remarks>
/// Québec.ca précise que les conditions de travail prévalent sur cette liste : si une convention déplace un congé,
/// ajouter ou retirer des dates avec <c>Booking:JoursFermesSupplementaires</c> ou <c>Booking:ExclureJoursFeriesQuebec</c>.
/// </remarks>
public static class JoursFeriesQuebec
{
    /// <summary>Jours fériés de l'année, du 1er janvier au 31 décembre, avec leur nom.</summary>
    public static IReadOnlyList<(DateOnly Date, string Nom)> Annee(int annee)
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

    public static bool Est(DateOnly jour) => Annee(jour.Year).Any(f => f.Date == jour);

    /// <summary>Nom du jour férié, ou <c>null</c> si le jour n'est pas férié.</summary>
    public static string? Nom(DateOnly jour) => Annee(jour.Year).Where(f => f.Date == jour).Select(f => f.Nom).FirstOrDefault();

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
