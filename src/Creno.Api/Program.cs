using System.Text.Json.Serialization;
using Creno.Api.Common;
using Creno.Api.Common.Auth;
using Creno.Api.Common.Data;
using Creno.Api.Common.Endpoints;
using Creno.Api.Common.Graph;
using Creno.Api.Common.Scheduling;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<CrenoDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Creno")
        ?? throw new InvalidOperationException("ConnectionStrings:Creno est obligatoire.")));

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

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapFeatureEndpoints();

app.Run();

/// <summary>Exposé pour les tests d'intégration (<c>WebApplicationFactory</c>).</summary>
public partial class Program;
