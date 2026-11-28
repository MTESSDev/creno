using System.Text.Json.Serialization;
using Creno.Api.Common;
using Creno.Api.Common.Auth;
using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Creno.Api.Common.Graph;
using Creno.Api.Common.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

var builder = WebApplication.CreateBuilder(args);

// Base de données : SQL Server (par défaut) ou « Memory » = données en mémoire rechargées au démarrage, sans aucun serveur SQL
// (démonstration, essais d'intégration). En mode Memory, tout repart de zéro à chaque redémarrage du processus.
var fournisseur = builder.Configuration["Database:Provider"] ?? "SqlServer";
if (fournisseur.Equals("Memory", StringComparison.OrdinalIgnoreCase))
{
    // Nom de la base en mémoire : deux hôtes du même processus avec le même nom partagent leurs données (tests : un nom par test).
    var nomMemoire = builder.Configuration["Database:Name"] ?? "creno";
    builder.Services.AddDbContext<CrenoDbContext>(o => o
        .UseInMemoryDatabase(nomMemoire)
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
    builder.Services.AddHostedService<DemoDataSeeder>();
}
else
{
    builder.Services.AddDbContext<CrenoDbContext>(o =>
        o.UseSqlServer(builder.Configuration.GetConnectionString("Creno")
            ?? throw new InvalidOperationException("ConnectionStrings:Creno est obligatoire (ou Database:Provider=Memory).")));
}

builder.Services.Configure<BookingOptions>(builder.Configuration.GetSection(BookingOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddGraphBooking(builder.Configuration);
builder.Services.AddCrenoAuth(builder.Configuration, builder.Environment);

builder.Services.AddScoped<AvailabilityService>();
builder.Services.AddScoped<RendezVousStore>();
builder.Services.AddScoped<ReservationCancelService>();

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<CrenoExceptionHandler>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok", donnees = fournisseur })).AllowAnonymous();
app.MapFeatureEndpoints();

app.Run();

/// <summary>Exposé pour les tests d'intégration (<c>WebApplicationFactory</c>).</summary>
public partial class Program;
