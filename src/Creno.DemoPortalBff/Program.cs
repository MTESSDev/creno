using Creno.DemoPortalBff;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<CrenoOptions>(builder.Configuration.GetSection(CrenoOptions.Section));
builder.Services.Configure<DemoOptions>(builder.Configuration.GetSection(DemoOptions.Section));

// Client typé de Creno.Api : la clé API est ajoutée ici, côté serveur, et n'atteint jamais le navigateur.
builder.Services.AddHttpClient<CrenoApiClient>((sp, http) =>
{
    var options = sp.GetRequiredService<IOptions<CrenoOptions>>().Value;
    http.BaseAddress = new Uri(options.BaseUrl);
    http.Timeout = TimeSpan.FromSeconds(30);
    if (!string.IsNullOrEmpty(options.ApiKey)) http.DefaultRequestHeaders.Add("X-Api-Key", options.ApiKey);
});

// Session du portail hôte (ici simulée) : cookie HttpOnly, SameSite=Strict. Pas de redirection, uniquement des 401/403 pour le widget.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "demo_portal_session";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromHours(1);
        o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
    });
builder.Services.AddAuthorization();
builder.Services.AddProblemDetails();

// Derrière un reverse proxy qui termine le TLS (nginx, IIS) : le BFF ne voit que du HTTP. On fait confiance à X-Forwarded-Proto / -For
// (le cookie de session est alors marqué « Secure »). À activer seulement si le BFF n'est joignable QUE par ce proxy.
var faireConfianceAuProxy = builder.Configuration.GetValue<bool>("Portal:FaireConfianceAuxEnTetesProxy");
if (faireConfianceAuProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
    });
}

var app = builder.Build();

if (faireConfianceAuProxy) app.UseForwardedHeaders();

// Les routes du BFF sont écrites sans préfixe ; le préfixe public « /portal-bff » est retiré ici (cas de `vite` et des tests, où la requête
// arrive avec le préfixe). Hébergé comme application IIS sous /portal-bff, IIS fournit déjà ce préfixe : il n'est alors pas répété.
app.UsePathBase("/portal-bff");
app.UseRouting();

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapPortalEndpoints(app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Demo:Enabled"));

app.Run();

/// <summary>Exposé pour les tests d'intégration (<c>WebApplicationFactory</c>).</summary>
public partial class Program;
