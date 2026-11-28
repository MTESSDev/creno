using Creno.DemoPortalBff;
using Microsoft.AspNetCore.Authentication.Cookies;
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

var app = builder.Build();

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapPortalEndpoints(app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Demo:Enabled"));

app.Run();

/// <summary>Exposé pour les tests d'intégration (<c>WebApplicationFactory</c>).</summary>
public partial class Program;
