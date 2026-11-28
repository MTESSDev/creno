using Microsoft.AspNetCore.Diagnostics;

namespace Creno.Api.Common;

/// <summary>Erreur métier convertie en <c>ProblemDetails</c> (RFC 9457) par <see cref="CrenoExceptionHandler"/>.</summary>
public sealed class DomainProblemException(int status, string title, string? detail = null) : Exception(detail ?? title)
{
    public int Status { get; } = status;
    public string Title { get; } = title;
    public string? Detail { get; } = detail;

    public static DomainProblemException NotFound(string detail) => new(StatusCodes.Status404NotFound, "Ressource introuvable", detail);
    public static DomainProblemException Conflict(string detail) => new(StatusCodes.Status409Conflict, "Conflit", detail);
    public static DomainProblemException Forbidden(string detail) => new(StatusCodes.Status403Forbidden, "Accès refusé", detail);
    public static DomainProblemException Invalid(string detail) => new(StatusCodes.Status422UnprocessableEntity, "Requête non traitable", detail);
}

public sealed class CrenoExceptionHandler(ILogger<CrenoExceptionHandler> logger, IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        var (status, title, detail) = exception switch
        {
            DomainProblemException d => (d.Status, d.Title, d.Detail),
            Graph.GraphUnavailableException g => (StatusCodes.Status502BadGateway, "Microsoft Graph indisponible", g.Message),
            OperationCanceledException => (StatusCodes.Status499ClientClosedRequest, "Requête annulée", null),
            _ => (StatusCodes.Status500InternalServerError, "Erreur interne", null),
        };

        if (status >= 500) logger.LogError(exception, "Erreur non gérée sur {Path}", http.Request.Path);
        http.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            Exception = exception,
            ProblemDetails = { Status = status, Title = title, Detail = detail },
        });
    }
}
