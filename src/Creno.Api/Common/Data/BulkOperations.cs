using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Common.Data;

/// <summary>
/// Écritures en masse indépendantes du fournisseur : <c>ExecuteDelete</c> (une seule requête) sur SQL Server,
/// chargement puis suppression en mémoire avec le fournisseur InMemory (mode démonstration sans serveur SQL),
/// qui ne connaît pas <c>ExecuteDelete</c>.
/// </summary>
public static class BulkOperations
{
    /// <returns>Le nombre de lignes supprimées.</returns>
    public static async Task<int> SupprimerAsync<T>(this IQueryable<T> query, DbContext db, CancellationToken ct = default) where T : class
    {
        if (db.Database.IsRelational()) return await query.ExecuteDeleteAsync(ct);

        var lignes = await query.ToListAsync(ct);
        db.RemoveRange(lignes);
        await db.SaveChangesAsync(ct);
        return lignes.Count;
    }
}
