using Microsoft.EntityFrameworkCore;

namespace Creno.Api.Common.Data;

/// <summary>
/// Modèle EF aligné sur <c>database/001_schema.sql</c> (le schéma est géré par scripts SQL explicites, pas par migrations).
/// </summary>
public class CrenoDbContext(DbContextOptions<CrenoDbContext> options) : DbContext(options)
{
    public DbSet<Equipe> Equipes => Set<Equipe>();
    public DbSet<EquipeMembre> EquipeMembres => Set<EquipeMembre>();
    public DbSet<Bureau> Bureaux => Set<Bureau>();
    public DbSet<EquipeBureau> EquipeBureaux => Set<EquipeBureau>();
    public DbSet<BureauDebordement> BureauDebordements => Set<BureauDebordement>();
    public DbSet<Profil> Profils => Set<Profil>();
    public DbSet<Agent> Agents => Set<Agent>();
    public DbSet<AgentProfil> AgentProfils => Set<AgentProfil>();
    public DbSet<RendezVous> RendezVous => Set<RendezVous>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Equipe>(e =>
        {
            e.ToTable("Equipes");
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(50);
            e.Property(x => x.Nom).HasMaxLength(200);
            e.Property(x => x.LigneAffaires).HasMaxLength(200);
        });

        b.Entity<EquipeMembre>(e =>
        {
            e.ToTable("EquipeMembres");
            e.HasKey(x => new { x.EquipeId, x.EntraUserId });
            e.Property(x => x.EntraUserId).HasMaxLength(256);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        });

        b.Entity<Bureau>(e =>
        {
            e.ToTable("Bureaux");
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(50);
            e.Property(x => x.Nom).HasMaxLength(200);
            e.Property(x => x.FuseauHoraire).HasMaxLength(100);
            e.Property(x => x.Adresse).HasMaxLength(300);
            e.Property(x => x.HeureOuverture).HasColumnType("time(0)");
            e.Property(x => x.HeureFermeture).HasColumnType("time(0)");
        });

        b.Entity<EquipeBureau>(e =>
        {
            e.ToTable("EquipeBureaux");
            e.HasKey(x => new { x.EquipeId, x.BureauId });
            e.HasOne(x => x.Bureau).WithMany().HasForeignKey(x => x.BureauId);
        });

        b.Entity<BureauDebordement>(e =>
        {
            e.ToTable("BureauDebordement");
            e.HasKey(x => new { x.EquipeId, x.BureauSourceId, x.BureauCibleId });
        });

        b.Entity<Profil>(e =>
        {
            e.ToTable("Profils");
            e.HasIndex(x => new { x.EquipeId, x.Code }).IsUnique();
            e.Property(x => x.Code).HasMaxLength(50);
            e.Property(x => x.Nom).HasMaxLength(200);
            e.Property(x => x.ModesPermis).HasConversion<int>();
        });

        b.Entity<Agent>(e =>
        {
            e.ToTable("Agents");
            e.HasIndex(x => x.EntraUserId).IsUnique();
            e.Property(x => x.EntraUserId).HasMaxLength(256);
            e.Property(x => x.NomComplet).HasMaxLength(200);
        });

        b.Entity<AgentProfil>(e =>
        {
            e.ToTable("AgentProfils");
            e.HasKey(x => new { x.AgentId, x.ProfilId });
        });

        b.Entity<RendezVous>(e =>
        {
            e.ToTable("RendezVous");
            e.Property(x => x.DebutUtc).HasColumnType("datetimeoffset(0)");
            e.Property(x => x.FinUtc).HasColumnType("datetimeoffset(0)");
            e.Property(x => x.DateCreationUtc).HasColumnType("datetimeoffset(0)").HasDefaultValueSql("SYSDATETIMEOFFSET()");
            e.Property(x => x.Statut).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Mode).HasConversion<int>();
            e.Property(x => x.ClientReferenceExterne).HasMaxLength(200);
            e.Property(x => x.ClientNom).HasMaxLength(200);
            e.Property(x => x.ClientCourriel).HasMaxLength(256);
            e.Property(x => x.GraphEventId).HasMaxLength(512);
            e.Property(x => x.TeamsJoinUrl).HasMaxLength(2000);
        });
    }
}
