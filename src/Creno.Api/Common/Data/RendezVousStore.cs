using System.Collections.Concurrent;
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Common.Data;

public enum InsertOutcome { Inserted, Conflict }

/// <summary>
/// Écritures de rendez-vous avec verrou global d'agent (toutes équipes confondues).
/// Un agent partagé entre deux équipes ne peut pas être réservé deux fois sur des plages qui se chevauchent,
/// même si les deux requêtes arrivent en même temps.
/// </summary>
public sealed class RendezVousStore(CrenoDbContext db)
{
    private const int LockTimeoutMs = 5000;

    /// <summary>Verrous par agent du mode « données en mémoire » (un seul processus : un verrou en mémoire suffit).</summary>
    private static readonly ConcurrentDictionary<int, SemaphoreSlim> VerrousAgents = new();

    /// <summary>
    /// SQL Server : sous <c>sp_getapplock</c> (verrou exclusif de transaction par agent), vérifie le chevauchement
    /// (<c>DebutUtc &lt; @Fin AND FinUtc &gt; @Debut</c>, rendez-vous non annulés) puis insère le rendez-vous « En cours ».
    /// L'index unique filtré <c>(AgentId, DebutUtc) WHERE Statut &lt;&gt; 'Annule'</c> reste le filet de sécurité de la base.
    /// Mode mémoire : même vérification sous un verrou par agent en mémoire.
    /// </summary>
    public async Task<InsertOutcome> TryInsertAsync(RendezVous rdv, CancellationToken ct = default)
        => db.Database.IsSqlServer() ? await TryInsertSqlServerAsync(rdv, ct) : await TryInsertEnMemoireAsync(rdv, ct);

    private async Task<InsertOutcome> TryInsertSqlServerAsync(RendezVous rdv, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var lockResult = new SqlParameter("@result", SqlDbType.Int) { Direction = ParameterDirection.Output };
        await db.Database.ExecuteSqlRawAsync(
            "EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = @timeout;",
            [lockResult, new SqlParameter("@resource", $"creno:agent:{rdv.AgentId}"), new SqlParameter("@timeout", LockTimeoutMs)],
            ct);
        if ((int)lockResult.Value < 0) return InsertOutcome.Conflict; // délai dépassé : un autre appel tient l'agent

        if (await ChevaucheAsync(rdv, ct)) return InsertOutcome.Conflict;

        db.RendezVous.Add(rdv);
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return InsertOutcome.Inserted;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            db.Entry(rdv).State = EntityState.Detached;
            return InsertOutcome.Conflict;
        }
    }

    private async Task<InsertOutcome> TryInsertEnMemoireAsync(RendezVous rdv, CancellationToken ct)
    {
        var verrou = VerrousAgents.GetOrAdd(rdv.AgentId, _ => new SemaphoreSlim(1, 1));
        if (!await verrou.WaitAsync(LockTimeoutMs, ct)) return InsertOutcome.Conflict;
        try
        {
            if (await ChevaucheAsync(rdv, ct)) return InsertOutcome.Conflict;
            db.RendezVous.Add(rdv);
            await db.SaveChangesAsync(ct);
            return InsertOutcome.Inserted;
        }
        finally
        {
            verrou.Release();
        }
    }

    private Task<bool> ChevaucheAsync(RendezVous rdv, CancellationToken ct)
        => db.RendezVous.AnyAsync(r =>
            r.AgentId == rdv.AgentId && r.Statut != StatutRendezVous.Annule && r.DebutUtc < rdv.FinUtc && r.FinUtc > rdv.DebutUtc, ct);

    public async Task<int> ConfirmAsync(Guid id, string graphEventId, string? teamsJoinUrl, CancellationToken ct = default)
    {
        if (db.Database.IsRelational())
            return await db.RendezVous.Where(r => r.Id == id && r.Statut == StatutRendezVous.EnCours)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.Statut, StatutRendezVous.Confirme)
                    .SetProperty(r => r.GraphEventId, graphEventId)
                    .SetProperty(r => r.TeamsJoinUrl, teamsJoinUrl), ct);

        var rdv = await db.RendezVous.FirstOrDefaultAsync(r => r.Id == id && r.Statut == StatutRendezVous.EnCours, ct);
        if (rdv is null) return 0;
        rdv.Statut = StatutRendezVous.Confirme;
        rdv.GraphEventId = graphEventId;
        rdv.TeamsJoinUrl = teamsJoinUrl;
        await db.SaveChangesAsync(ct);
        return 1;
    }

    /// <summary>Passe à « Annulé » : libère immédiatement le créneau (l'index et la vérification ignorent les annulés).</summary>
    public async Task<int> CancelAsync(Guid id, CancellationToken ct = default)
    {
        if (db.Database.IsRelational())
            return await db.RendezVous.Where(r => r.Id == id && r.Statut != StatutRendezVous.Annule)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Statut, StatutRendezVous.Annule), ct);

        var rdv = await db.RendezVous.FirstOrDefaultAsync(r => r.Id == id && r.Statut != StatutRendezVous.Annule, ct);
        if (rdv is null) return 0;
        rdv.Statut = StatutRendezVous.Annule;
        await db.SaveChangesAsync(ct);
        return 1;
    }
}
