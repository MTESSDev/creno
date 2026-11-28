using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Creno.DemoPortalBff;

public sealed class CrenoOptions
{
    public const string Section = "Creno";

    /// <summary>Adresse de Creno.Api (jamais exposée au navigateur).</summary>
    public string BaseUrl { get; set; } = "http://localhost:5006";

    /// <summary>Clé API serveur-à-serveur : reste côté BFF.</summary>
    public string ApiKey { get; set; } = "";

    /// <summary>Combinaisons que ce portail a le droit de réserver. Tout le reste est refusé (403).</summary>
    public List<CombinaisonAutorisee> Autorises { get; set; } = [];

    public bool EstAutorise(string? equipe, string? profil, string? bureau) =>
        Autorises.Any(a =>
            string.Equals(a.EquipeCode, equipe, StringComparison.Ordinal) &&
            a.ProfilCodes.Contains(profil ?? "", StringComparer.Ordinal) &&
            a.BureauCodes.Contains(bureau ?? "", StringComparer.Ordinal));
}

public sealed class CombinaisonAutorisee
{
    public string EquipeCode { get; set; } = "";
    public List<string> ProfilCodes { get; set; } = [];
    public List<string> BureauCodes { get; set; } = [];
}

/// <summary>Réponse de Creno.Api, relayée telle quelle (statut + corps JSON).</summary>
public sealed record UpstreamResponse(int Status, string ContentType, string Body)
{
    public bool IsSuccess => Status is >= 200 and < 300;

    public JsonNode? Json() => string.IsNullOrWhiteSpace(Body) ? null : JsonNode.Parse(Body);
}

/// <summary>Client typé de Creno.Api : ajoute la clé API (par <c>DefaultRequestHeaders</c>) et convertit les pannes réseau en 503.</summary>
public sealed class CrenoApiClient(HttpClient http, IOptions<CrenoOptions> options, ILogger<CrenoApiClient> logger)
{
    public Task<UpstreamResponse> GetDisponibilitesAsync(string equipeCode, string profilCode, string bureauCode, string debut, string fin, string? mode, CancellationToken ct)
    {
        var query = new Dictionary<string, string?>
        {
            ["equipeCode"] = equipeCode, ["profilCode"] = profilCode, ["bureauCode"] = bureauCode, ["debut"] = debut, ["fin"] = fin,
        };
        if (!string.IsNullOrWhiteSpace(mode)) query["mode"] = mode; // « virtuel » ou « enPersonne » : l'API refuse toute autre valeur
        var qs = string.Join('&', query.Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value ?? "")}"));
        return SendAsync(new HttpRequestMessage(HttpMethod.Get, $"/api/disponibilites?{qs}"), ct);
    }

    public Task<UpstreamResponse> CreerReservationAsync(object body, CancellationToken ct)
        => SendAsync(new HttpRequestMessage(HttpMethod.Post, "/api/reservations") { Content = JsonContent.Create(body) }, ct);

    public Task<UpstreamResponse> AnnulerReservationAsync(Guid id, string clientReferenceExterne, CancellationToken ct)
        => SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/reservations/{id}?clientReferenceExterne={Uri.EscapeDataString(clientReferenceExterne)}"), ct);

    private async Task<UpstreamResponse> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/json";
            return new UpstreamResponse((int)response.StatusCode, contentType, body);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Creno.Api injoignable ({Url}).", options.Value.BaseUrl);
            return Problem(HttpStatusCode.ServiceUnavailable, "Service indisponible", "Le service de réservation est momentanément indisponible.");
        }
    }

    public static UpstreamResponse Problem(HttpStatusCode status, string title, string detail) =>
        new((int)status, "application/problem+json",
            JsonSerializer.Serialize(new { type = "about:blank", title, status = (int)status, detail }));
}
