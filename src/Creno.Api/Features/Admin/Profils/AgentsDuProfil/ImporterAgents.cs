using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Creno.Api.Common.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Features.Admin.Profils.AgentsDuProfil;

/// <summary>
/// <c>POST /api/admin/equipes/{equipeId}/profils/{profilId}/agents/importer</c> — initialise ou met à jour les agents d'un profil
/// à partir d'une liste brute de courriels collée (séparés par « ; », ou un par ligne, ou copiés du champ « À » d'Outlook).
/// <list type="bullet">
/// <item><c>simuler = true</c> : analyse seulement (rapport), rien n'est écrit.</item>
/// <item><c>remplacer = false</c> : ajoute les agents manquants (les priorités existantes sont conservées).</item>
/// <item><c>remplacer = true</c> : le profil ne contiendra plus que les agents de la liste (les autres sont retirés).</item>
/// </list>
/// Les agents sont reconnus par leur courriel (identifiant Entra ID) ; seuls les agents actifs du catalogue sont affectés.
/// </summary>
public sealed class ImporterAgents : IEndpoint
{
    public const int MaxCourriels = 5000;
    public const int MaxCaracteres = 500_000;
    private const int TailleEchantillon = 50;

    public sealed record Request(string? Liste, int Priorite, bool Remplacer, bool Simuler);

    /// <param name="Simulation">Vrai si rien n'a été écrit.</param>
    /// <param name="CourrielsLus">Courriels distincts trouvés dans la liste.</param>
    /// <param name="Reconnus">Courriels qui correspondent à un agent actif du catalogue.</param>
    /// <param name="AAjouter">Agents actifs reconnus qui ne sont pas encore affectés (ajoutés si ce n'est pas une simulation).</param>
    /// <param name="DejaAffectes">Agents reconnus déjà affectés au profil (conservés tels quels).</param>
    /// <param name="ARetirer">Mode « remplacer » : agents affectés absents de la liste (retirés si ce n'est pas une simulation).</param>
    public sealed record Rapport(
        bool Simulation, int CourrielsLus, int Reconnus, int AAjouter, int DejaAffectes, int ARetirer,
        int NbInconnus, IReadOnlyList<string> Inconnus, int NbInactifs, IReadOnlyList<string> Inactifs,
        int NbIllisibles, IReadOnlyList<string> Illisibles);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapEquipeGroup(requireGestionnaire: true)
            .MapPost("/profils/{profilId:int}/agents/importer", HandleAsync)
            .WithName("ImporterAgents");

    private static async Task<IResult> HandleAsync(int equipeId, int profilId, Request request, CrenoDbContext db, CancellationToken ct)
    {
        var v = new Validation().Range(nameof(Request.Priorite), request.Priorite, 1, 1000);
        if (string.IsNullOrWhiteSpace(request.Liste)) v.Add(nameof(Request.Liste), "Collez au moins un courriel.");
        else if (request.Liste.Length > MaxCaracteres) v.Add(nameof(Request.Liste), $"La liste dépasse {MaxCaracteres} caractères.");
        if (!v.IsValid) return v.ToResult();
        if (!await ProfilScope.ExisteAsync(db, equipeId, profilId, ct)) return ProfilScope.NonTrouve();

        var lus = ListeCourriels.Extraire(request.Liste);
        if (lus.Courriels.Count == 0)
            return Results.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Requête non traitable",
                detail: "Aucun courriel reconnu dans la liste.");
        if (lus.Courriels.Count > MaxCourriels)
            return Results.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Requête non traitable",
                detail: $"Plus de {MaxCourriels} courriels : divisez la liste.");

        var agents = await db.Agents.AsNoTracking()
            .Where(a => lus.Courriels.Contains(a.EntraUserId))
            .Select(a => new { a.Id, a.EntraUserId, a.NomComplet, a.Actif }).ToListAsync(ct);

        var trouves = agents.ToDictionary(a => a.EntraUserId, StringComparer.OrdinalIgnoreCase);
        var inconnus = lus.Courriels.Where(c => !trouves.ContainsKey(c)).ToList();
        var actifs = agents.Where(a => a.Actif).ToList();
        var inactifs = agents.Where(a => !a.Actif).Select(a => a.NomComplet).ToList();

        var existants = await db.AgentProfils.Where(ap => ap.ProfilId == profilId).Select(ap => ap.AgentId).ToListAsync(ct);
        var idsActifs = actifs.Select(a => a.Id).ToHashSet();
        var aAjouter = idsActifs.Except(existants).ToList();
        var deja = idsActifs.Intersect(existants).Count();
        var aRetirer = request.Remplacer ? existants.Where(id => !idsActifs.Contains(id)).ToList() : [];

        if (!request.Simuler && (aAjouter.Count > 0 || aRetirer.Count > 0))
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            if (aRetirer.Count > 0)
                await db.AgentProfils.Where(ap => ap.ProfilId == profilId && aRetirer.Contains(ap.AgentId)).SupprimerAsync(db, ct);
            db.AgentProfils.AddRange(aAjouter.Select(id => new AgentProfil { ProfilId = profilId, AgentId = id, Priorite = request.Priorite }));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        return Results.Ok(new Rapport(
            request.Simuler, lus.Courriels.Count, actifs.Count, aAjouter.Count, deja, aRetirer.Count,
            inconnus.Count, [.. inconnus.Take(TailleEchantillon)], inactifs.Count, [.. inactifs.Take(TailleEchantillon)],
            lus.Illisibles.Count, [.. lus.Illisibles.Take(TailleEchantillon)]));
    }
}
