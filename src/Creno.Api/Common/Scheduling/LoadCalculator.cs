namespace Creno.Api.Common.Scheduling;

/// <summary>Charge d'un couple (équipe, bureau) pour un jour : rendez-vous confirmés / capacité maximale du jour.</summary>
public static class LoadCalculator
{
    /// <summary>Pourcentage de charge. Une capacité nulle ou négative est considérée comme pleine (100 %).</summary>
    public static double ChargePct(int confirmes, int capaciteMaxJour)
        => capaciteMaxJour <= 0 ? 100 : confirmes * 100.0 / capaciteMaxJour;

    /// <summary>
    /// Vrai si le bureau a atteint son seuil de débordement (<c>ChargePct &gt;= SeuilDebordementPct</c>).
    /// Comparaison en entiers pour éviter toute erreur d'arrondi à la frontière (ex. 17/20 pour un seuil de 85 %).
    /// </summary>
    public static bool SeuilAtteint(int confirmes, int capaciteMaxJour, int seuilDebordementPct)
        => capaciteMaxJour <= 0 || confirmes * 100 >= seuilDebordementPct * capaciteMaxJour;
}
