using Azure.Identity;
using Microsoft.Extensions.Options;
using Microsoft.Graph;

namespace Creno.Api.Common.Graph;

public static class GraphServiceCollectionExtensions
{
    /// <summary>
    /// Enregistre <see cref="IGraphBookingService"/> : la version simulée si <c>Graph:UseFake</c>, sinon Microsoft Graph
    /// avec un <see cref="ClientSecretCredential"/> et un <see cref="GraphServiceClient"/> en Singleton.
    /// </summary>
    public static IServiceCollection AddGraphBooking(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<GraphOptions>().Bind(configuration.GetSection(GraphOptions.Section));
        var options = configuration.GetSection(GraphOptions.Section).Get<GraphOptions>() ?? new GraphOptions();

        if (options.UseFake)
        {
            services.AddSingleton<IGraphBookingService, FakeGraphBookingService>();
            return services;
        }

        var missing = new[]
        {
            (options.TenantId, "Graph:TenantId"), (options.ClientId, "Graph:ClientId"),
            (options.ClientSecret, "Graph:ClientSecret"), (options.AnchorUser, "Graph:AnchorUser"),
        }.Where(x => string.IsNullOrWhiteSpace(x.Item1)).Select(x => x.Item2).ToArray();
        if (missing.Length > 0)
            throw new InvalidOperationException(
                $"Configuration Microsoft Graph incomplète : {string.Join(", ", missing)}. Renseignez-les ou activez Graph:UseFake=true en développement.");

        services.AddSingleton(_ => new ClientSecretCredential(options.TenantId, options.ClientId, options.ClientSecret));
        services.AddSingleton(sp => new GraphServiceClient(sp.GetRequiredService<ClientSecretCredential>(), ["https://graph.microsoft.com/.default"]));
        services.AddSingleton<IGraphBookingService, GraphBookingService>();
        return services;
    }
}
