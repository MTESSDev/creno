using System.Text.RegularExpressions;

namespace Creno.Api.Common.Scheduling;

/// <summary>Résultat de la lecture d'une liste brute de courriels collée par un utilisateur.</summary>
/// <param name="Courriels">Courriels distincts (insensibles à la casse), dans l'ordre d'apparition, en minuscules.</param>
/// <param name="Illisibles">Morceaux non vides de la liste (séparés par « ; » ou une fin de ligne) qui ne contiennent aucun courriel.</param>
public sealed record CourrielsExtraits(IReadOnlyList<string> Courriels, IReadOnlyList<string> Illisibles);

/// <summary>
/// Lecture tolérante d'une liste collée : « a@x.ca; b@x.ca », une adresse par ligne, ou le champ « À » d'Outlook
/// (« Tremblay, Alice &lt;a@x.ca&gt;; Roy, Chantal &lt;c@x.ca&gt; »). Le séparateur de listes est le point-virgule ; la virgule
/// n'en est pas un (elle sépare « nom, prénom »). Seuls les courriels comptent : les noms affichés sont ignorés.
/// </summary>
public static partial class ListeCourriels
{
    public static CourrielsExtraits Extraire(string? liste)
    {
        var courriels = new List<string>();
        var vus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var illisibles = new List<string>();
        if (string.IsNullOrWhiteSpace(liste)) return new CourrielsExtraits(courriels, illisibles);

        foreach (var morceau in SeparateurListe().Split(liste))
        {
            var texte = morceau.Trim();
            if (texte.Length == 0) continue;

            var trouves = Courriel().Matches(texte);
            if (trouves.Count == 0)
            {
                illisibles.Add(texte.Length > 80 ? texte[..80] + "…" : texte);
                continue;
            }
            foreach (Match m in trouves)
                if (vus.Add(m.Value)) courriels.Add(m.Value.ToLowerInvariant());
        }
        return new CourrielsExtraits(courriels, illisibles);
    }

    [GeneratedRegex(@"[;\r\n]+")]
    private static partial Regex SeparateurListe();

    [GeneratedRegex(@"[A-Za-z0-9._%+'\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}")]
    private static partial Regex Courriel();
}
