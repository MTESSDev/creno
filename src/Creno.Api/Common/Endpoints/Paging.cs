using Creno.Api.Common.Data;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Common.Endpoints;

/// <summary>Paramètres communs des listes volumineuses (un catalogue peut compter des centaines d'agents) : recherche, filtre de bureau, page.</summary>
public sealed record ListeQuery(string? Q, int? BureauId, int? Page, int? TaillePage)
{
    public const int TaillePageParDefaut = 25;
    public const int TaillePageMax = 100;

    public int PageEffective => Math.Max(1, Page ?? 1);
    public int TailleEffective => Math.Clamp(TaillePage ?? TaillePageParDefaut, 1, TaillePageMax);
    public string? Terme => string.IsNullOrWhiteSpace(Q) ? null : Q.Trim();
}

/// <summary>Une page de résultats ; <c>Total</c> est le nombre d'éléments correspondant aux filtres, toutes pages confondues.</summary>
public sealed record Page<T>(int Total, int Numero, int TaillePage, IReadOnlyList<T> Items)
{
    public int NbPages => Math.Max(1, (int)Math.Ceiling(Total / (double)TaillePage));
}

public static class PagingExtensions
{
    /// <summary>Compte puis lit une seule page : jamais plus de <see cref="ListeQuery.TaillePageMax"/> éléments chargés.</summary>
    public static async Task<Page<T>> ToPageAsync<T>(this IQueryable<T> query, ListeQuery q, CancellationToken ct)
    {
        var total = await query.CountAsync(ct);
        var taille = q.TailleEffective;
        // Page hors limites (liste réduite entre-temps) : on revient à la dernière page existante.
        var numero = Math.Min(q.PageEffective, Math.Max(1, (int)Math.Ceiling(total / (double)taille)));
        var items = await query.Skip((numero - 1) * taille).Take(taille).ToListAsync(ct);
        return new Page<T>(total, numero, taille, items);
    }
}

public static class AgentQueries
{
    /// <summary>Recherche par nom ou courriel (insensible à la casse et aux accents selon la collation de la base) et filtre par bureau.</summary>
    public static IQueryable<Agent> Filtrer(this IQueryable<Agent> agents, ListeQuery q)
    {
        if (q.Terme is { } terme)
        {
            var motif = $"%{terme.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[")}%";
            agents = agents.Where(a => EF.Functions.Like(a.NomComplet, motif, "\\") || EF.Functions.Like(a.EntraUserId, motif, "\\"));
        }
        if (q.BureauId is { } bureauId) agents = agents.Where(a => a.BureauId == bureauId);
        return agents;
    }
}
