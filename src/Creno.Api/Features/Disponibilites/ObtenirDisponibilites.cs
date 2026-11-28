using Creno.Api.Common;
using Creno.Api.Common.Auth;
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
    public sealed record Query(string? EquipeCode, string? ProfilCode, string? BureauCode, DateTimeOffset? Debut, DateTimeOffset? Fin);

    public sealed record BureauDto(int Id, string Code, string Nom, string FuseauHoraire);

    public sealed record CreneauDto(DateTimeOffset DebutUtc, DateTimeOffset FinUtc, BureauDto BureauAssigne, bool EstDebordement);

    /// <param name="BureauDemande">Bureau demandé, avec son fuseau : c'est le fuseau de référence pour afficher les heures au client
    /// (les bureaux sont à Montréal, heure de l'Est, ou aux Îles-de-la-Madeleine, heure de l'Atlantique).</param>
    public sealed record Response(
        string EquipeCode, string ProfilCode, string BureauDemandeCode, BureauDto BureauDemande, int DureeMinutes, IReadOnlyList<CreneauDto> Creneaux);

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
        var plan = await availability.PlanAsync(q.EquipeCode!, q.ProfilCode!, q.BureauCode!, range, ct: ct);

        return Results.Ok(new Response(
            plan.Equipe.Code, plan.Profil.Code, plan.BureauDemande.Code,
            new BureauDto(plan.BureauDemande.Id, plan.BureauDemande.Code, plan.BureauDemande.Nom, plan.BureauDemande.FuseauHoraire),
            plan.Profil.DureeMinutes,
            [.. plan.Slots.Select(s => new CreneauDto(
                s.Range.Start, s.Range.End,
                new BureauDto(s.Office.BureauId, s.Office.Code, s.Office.Nom, s.Office.TimeZone.Id),
                s.EstDebordement))]));
    }

    private static Validation Validate(Query q, BookingOptions options)
    {
        var v = new Validation()
            .Required(nameof(Query.EquipeCode), q.EquipeCode, 50)
            .Required(nameof(Query.ProfilCode), q.ProfilCode, 50)
            .Required(nameof(Query.BureauCode), q.BureauCode, 50);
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
