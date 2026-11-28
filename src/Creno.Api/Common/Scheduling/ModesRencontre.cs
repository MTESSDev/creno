using Creno.Api.Common.Data;

namespace Creno.Api.Common.Scheduling;

/// <summary>Conversion entre <see cref="ModeRencontre"/> et ses valeurs JSON (<c>virtuel</c>, <c>enPersonne</c>).</summary>
public static class ModesRencontre
{
    public const string Virtuel = "virtuel";
    public const string EnPersonne = "enPersonne";

    public static string Texte(ModeRencontre mode) => mode == ModeRencontre.EnPersonne ? EnPersonne : Virtuel;

    /// <summary>Liste des modes offerts, virtuel d'abord.</summary>
    public static IReadOnlyList<string> Liste(ModeRencontre permis)
    {
        var liste = new List<string>(2);
        if (permis.HasFlag(ModeRencontre.Virtuel)) liste.Add(Virtuel);
        if (permis.HasFlag(ModeRencontre.EnPersonne)) liste.Add(EnPersonne);
        return liste;
    }

    /// <summary>Lit un mode transmis par un client ; <c>null</c> ou vide : <paramref name="parDefaut"/>. Retourne <c>false</c> si la valeur est inconnue.</summary>
    public static bool TryParse(string? texte, ModeRencontre parDefaut, out ModeRencontre mode)
    {
        mode = parDefaut;
        if (string.IsNullOrWhiteSpace(texte)) return true;
        if (string.Equals(texte, Virtuel, StringComparison.OrdinalIgnoreCase)) { mode = ModeRencontre.Virtuel; return true; }
        if (string.Equals(texte, EnPersonne, StringComparison.OrdinalIgnoreCase)) { mode = ModeRencontre.EnPersonne; return true; }
        return false;
    }

    /// <summary>Mode appliqué quand le client n'en précise pas : virtuel si le profil l'offre, sinon le seul mode offert.</summary>
    public static ModeRencontre ParDefaut(ModeRencontre permis) =>
        permis.HasFlag(ModeRencontre.Virtuel) ? ModeRencontre.Virtuel : ModeRencontre.EnPersonne;

    /// <summary>Convertit une liste de modes (JSON) en masque ; <c>null</c> si une valeur est inconnue ou si la liste est vide.</summary>
    public static ModeRencontre? VersMasque(IEnumerable<string>? modes)
    {
        if (modes is null) return null;
        var masque = (ModeRencontre)0;
        foreach (var m in modes)
        {
            if (!TryParse(m, ModeRencontre.Virtuel, out var mode) || string.IsNullOrWhiteSpace(m)) return null;
            masque |= mode;
        }
        return masque == 0 ? null : masque;
    }
}
