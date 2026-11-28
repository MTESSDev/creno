namespace Creno.Api.Common.Data;

public enum StatutRendezVous { EnCours, Confirme, Annule }

public enum RoleMembre { Gestionnaire, Agent }

public class Equipe
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public required string Nom { get; set; }
    public required string LigneAffaires { get; set; }
    public bool Actif { get; set; } = true;
}

public class EquipeMembre
{
    public int EquipeId { get; set; }
    public required string EntraUserId { get; set; }
    public RoleMembre Role { get; set; }
}

public class Bureau
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public required string Nom { get; set; }
    public string FuseauHoraire { get; set; } = "America/Toronto";
    public TimeOnly HeureOuverture { get; set; }
    public TimeOnly HeureFermeture { get; set; }
    public bool Actif { get; set; } = true;
}

public class EquipeBureau
{
    public int EquipeId { get; set; }
    public int BureauId { get; set; }
    public int CapaciteMaxJour { get; set; }
    public int SeuilDebordementPct { get; set; } = 85;
    public bool Actif { get; set; } = true;

    public Bureau? Bureau { get; set; }
}

public class BureauDebordement
{
    public int EquipeId { get; set; }
    public int BureauSourceId { get; set; }
    public int BureauCibleId { get; set; }
    public int Ordre { get; set; }
}

public class Profil
{
    public int Id { get; set; }
    public int EquipeId { get; set; }
    public required string Code { get; set; }
    public required string Nom { get; set; }
    public int DureeMinutes { get; set; }
    public int BufferAvantMinutes { get; set; }
    public int BufferApresMinutes { get; set; }
    public bool Actif { get; set; } = true;
}

public class Agent
{
    public int Id { get; set; }
    public required string EntraUserId { get; set; }
    public required string NomComplet { get; set; }
    public int BureauId { get; set; }
    public bool Actif { get; set; } = true;
}

public class AgentProfil
{
    public int AgentId { get; set; }
    public int ProfilId { get; set; }
    public int Priorite { get; set; } = 100;
}

public class RendezVous
{
    public Guid Id { get; set; }
    public int EquipeId { get; set; }
    public int ProfilId { get; set; }
    public int BureauDemandeId { get; set; }
    public int BureauAssigneId { get; set; }
    public int AgentId { get; set; }
    public bool EstDebordement { get; set; }
    public DateTimeOffset DebutUtc { get; set; }
    public DateTimeOffset FinUtc { get; set; }
    public required string ClientReferenceExterne { get; set; }
    public required string ClientNom { get; set; }
    public required string ClientCourriel { get; set; }
    public StatutRendezVous Statut { get; set; }
    public string? GraphEventId { get; set; }
    public string? TeamsJoinUrl { get; set; }
    public DateTimeOffset DateCreationUtc { get; set; }
}
