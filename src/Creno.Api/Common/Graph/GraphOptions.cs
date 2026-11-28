namespace Creno.Api.Common.Graph;

public sealed class GraphOptions
{
    public const string Section = "Graph";

    /// <summary>Utilise <see cref="FakeGraphBookingService"/> : aucun tenant Entra ID requis (développement local).</summary>
    public bool UseFake { get; set; }

    public string TenantId { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";

    /// <summary>Boîte utilisée comme point d'ancrage de <c>POST /users/{anchorUser}/calendar/getSchedule</c>.</summary>
    public string AnchorUser { get; set; } = "";

    /// <summary>Nombre maximal de courriels par appel getSchedule (limite Graph : 20).</summary>
    public int MaxBatchSize { get; set; } = 20;

    /// <summary>Nombre d'appels getSchedule simultanés.</summary>
    public int MaxParallelBatches { get; set; } = 3;

    public FakeGraphOptions Fake { get; set; } = new();
}

public sealed class FakeGraphOptions
{
    /// <summary>Courriels d'agents pour lesquels la création d'événement échoue (test du rollback en développement).</summary>
    public List<string> EchecCreationPourAgents { get; set; } = [];

    /// <summary>Ajoute des blocs occupés pseudo-aléatoires mais stables (dîner + une réunion par jour) pour chaque agent.</summary>
    public bool BlocsOccupesSimules { get; set; } = true;
}
