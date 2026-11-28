using Creno.Api.Common;
using Creno.Api.Common.Auth;
using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Creno.Api.Common.Scheduling;
using Microsoft.Extensions.Options;

namespace Creno.Api.Features.Disponibilites;

/// <summary>
/// <c>GET /api/disponibilites</c> — créneaux libres d'un profil, avec débordement automatique vers un bureau voisin.
/// Aucun nom d'agent n'est exposé : le client ne voit que des créneaux et le bureau retenu.
/// </summary>
public sealed class ObtenirDisponibilites : IEndpoint
{
    /// <param name="Mode"><c>virtuel</c> ou <c>enPersonne</c> ; absent : le mode par défaut du profil.</param>
    public sealed record Query(string? EquipeCode, string? ProfilCode, string? BureauCode, DateTimeOffset? Debut, DateTimeOffset? Fin, string? Mode);

    /// <param name="Adresse">Adresse du bureau, retournée seulement pour une rencontre en personne.</param>
    public sealed record BureauDto(int Id, string Code, string Nom, string FuseauHoraire, string? Adresse = null);

    public sealed record CreneauDto(DateTimeOffset DebutUtc, DateTimeOffset FinUtc, BureauDto BureauAssigne, bool EstDebordement);

    /// <param name="BureauDemande">Bureau demandé, avec son fuseau : c'est le fuseau de référence pour afficher les heures au client
    /// (les bureaux sont à Montréal, heure de l'Est, ou aux Îles-de-la-Madeleine, heure de l'Atlantique).</param>
    /// <param name="Mode">Mode des créneaux retournés.</param>
    /// <param name="ModesPermis">Modes offerts par le profil : le widget propose un choix s'il y en a deux.</param>
    public sealed record Response(
        string EquipeCode, string ProfilCode, string BureauDemandeCode, BureauDto BureauDemande, int DureeMinutes,
        string Mode, IReadOnlyList<string> ModesPermis, IReadOnlyList<CreneauDto> Creneaux);

    public void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/disponibilites", HandleAsync)
            .RequireAuthorization(Policies.Booking)
            .WithTags("Réservation")
            .WithName("ObtenirDisponibilites");

    private static async Task<IResult> HandleAsync(
        [AsParameters] Query q, AvailabilityService availability, IOptions<BookingOptions> options, CancellationToken ct)
    {
        var v = Validate(q, options.Value);
        if (!v.IsValid) return v.ToResult();

        var range = new TimeRange(q.Debut!.Value.ToUniversalTime(), q.Fin!.Value.ToUniversalTime());
        ModeRencontre? mode = string.IsNullOrWhiteSpace(q.Mode) ? null : (ModesRencontre.TryParse(q.Mode, ModeRencontre.Virtuel, out var m) ? m : null);
        var plan = await availability.PlanAsync(q.EquipeCode!, q.ProfilCode!, q.BureauCode!, range, mode, ct: ct);
        var enPersonne = plan.Mode == ModeRencontre.EnPersonne;
        var adresse = enPersonne ? plan.BureauDemande.Adresse : null;

        return Results.Ok(new Response(
            plan.Equipe.Code, plan.Profil.Code, plan.BureauDemande.Code,
            new BureauDto(plan.BureauDemande.Id, plan.BureauDemande.Code, plan.BureauDemande.Nom, plan.BureauDemande.FuseauHoraire, adresse),
            plan.Profil.DureeMinutes,
            ModesRencontre.Texte(plan.Mode), ModesRencontre.Liste(plan.Profil.ModesPermis),
            [.. plan.Slots.Select(s => new CreneauDto(
                s.Range.Start, s.Range.End,
                // En personne, il n'y a jamais de débordement : le bureau assigné est le bureau demandé, donc son adresse.
                new BureauDto(s.Office.BureauId, s.Office.Code, s.Office.Nom, s.Office.TimeZone.Id, adresse),
                s.EstDebordement))]));
    }

    private static Validation Validate(Query q, BookingOptions options)
    {
        var v = new Validation()
            .Required(nameof(Query.EquipeCode), q.EquipeCode, 50)
            .Required(nameof(Query.ProfilCode), q.ProfilCode, 50)
            .Required(nameof(Query.BureauCode), q.BureauCode, 50);
        if (!ModesRencontre.TryParse(q.Mode, ModeRencontre.Virtuel, out _))
            v.Add(nameof(Query.Mode), $"Valeurs permises : {ModesRencontre.Virtuel}, {ModesRencontre.EnPersonne}.");
        if (q.Debut is null) v.Add(nameof(Query.Debut), "Valeur obligatoire (date ISO 8601).");
        if (q.Fin is null) v.Add(nameof(Query.Fin), "Valeur obligatoire (date ISO 8601).");
        if (q.Debut is { } d && q.Fin is { } f)
        {
            if (f <= d) v.Add(nameof(Query.Fin), "Doit être postérieure à « debut ».");
            else if (f - d > TimeSpan.FromDays(options.MaxJoursRecherche))
                v.Add(nameof(Query.Fin), $"La plage ne peut pas dépasser {options.MaxJoursRecherche} jours.");
        }
        return v;
    }
}
