using System.Reflection;
using System.Text.RegularExpressions;

namespace Creno.Api.Common.Endpoints;

/// <summary>
/// Une tranche verticale (« slice ») = un cas d'usage = un fichier dans <c>Features/</c> : requête, réponse, validation,
/// traitement et route vivent ensemble. Chaque slice expose ses routes en implémentant cette interface.
/// </summary>
public interface IEndpoint
{
    void Map(IEndpointRouteBuilder app);
}

public static class EndpointExtensions
{
    /// <summary>Découvre et mappe tous les <see cref="IEndpoint"/> de l'assembly (aucune liste à maintenir à la main).</summary>
    public static IEndpointRouteBuilder MapFeatureEndpoints(this IEndpointRouteBuilder app, Assembly? assembly = null)
    {
        assembly ??= typeof(IEndpoint).Assembly;
        var endpoints = assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IEndpoint).IsAssignableFrom(t))
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .Select(t => (IEndpoint)Activator.CreateInstance(t)!);
        foreach (var endpoint in endpoints) endpoint.Map(app);
        return app;
    }
}

/// <summary>Accumulateur d'erreurs de validation, converti en <c>ValidationProblem</c> (400, ProblemDetails).</summary>
public sealed partial class Validation
{
    private readonly Dictionary<string, List<string>> _errors = [];

    public bool IsValid => _errors.Count == 0;

    public Validation Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var list)) _errors[field] = list = [];
        list.Add(message);
        return this;
    }

    public Validation Required(string field, string? value, int maxLength = 200)
    {
        if (string.IsNullOrWhiteSpace(value)) return Add(field, "Valeur obligatoire.");
        if (value.Length > maxLength) Add(field, $"Maximum {maxLength} caractères.");
        return this;
    }

    public Validation Code(string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Add(field, "Valeur obligatoire.");
        if (!CodePattern().IsMatch(value)) Add(field, "Lettres majuscules, chiffres et _ seulement (2 à 50 caractères).");
        return this;
    }

    public Validation Email(string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Add(field, "Valeur obligatoire.");
        if (value.Length > 256 || !EmailPattern().IsMatch(value)) Add(field, "Courriel invalide.");
        return this;
    }

    public Validation Range(string field, int value, int min, int max)
        => value < min || value > max ? Add(field, $"Doit être entre {min} et {max}.") : this;

    public IResult ToResult() => Results.ValidationProblem(
        _errors.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray()),
        title: "Données invalides",
        statusCode: StatusCodes.Status400BadRequest);

    [GeneratedRegex("^[A-Z0-9_]{2,50}$")]
    private static partial Regex CodePattern();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();
}
