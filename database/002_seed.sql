/*
  Créno — données de démonstration.
  - 2 équipes (lignes d'affaires distinctes), 3 bureaux (BSQ 001, 342 et 215), règles de débordement propres à chaque équipe
  - 6 profils, 8 agents dont 3 partagés entre les deux équipes (Chantal, Émilie, Hugo)
  - quelques rendez-vous confirmés le prochain jour ouvrable pour que le débordement soit visible :
    EQUIPE_A / bureau 001 est à 87,5 % (7/8) pour un seuil de 85 %.
  Ne fait rien si des équipes existent déjà (script rejouable).
  Les courriels sont fictifs (domaine réservé « .example »).
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;

IF EXISTS (SELECT 1 FROM dbo.Equipes)
BEGIN
    PRINT N'Seed ignoré : la base contient déjà des équipes.';
    RETURN;
END;

BEGIN TRANSACTION;

/* ── Équipes ── */
INSERT dbo.Equipes (Code, Nom, LigneAffaires) VALUES
 (N'EQUIPE_A', N'Équipe A — Services d''emploi',     N'Emploi et main-d''œuvre'),
 (N'EQUIPE_B', N'Équipe B — Aide financière',        N'Solidarité sociale');

DECLARE @EqA int = (SELECT Id FROM dbo.Equipes WHERE Code = N'EQUIPE_A');
DECLARE @EqB int = (SELECT Id FROM dbo.Equipes WHERE Code = N'EQUIPE_B');

/* ── Membres du dashboard ── */
INSERT dbo.EquipeMembres (EquipeId, EntraUserId, Role) VALUES
 (@EqA, N'gestionnaire.a@creno.example',   N'Gestionnaire'),
 (@EqB, N'gestionnaire.b@creno.example',   N'Gestionnaire'),
 (@EqA, N'directeur@creno.example',        N'Gestionnaire'),
 (@EqB, N'directeur@creno.example',        N'Gestionnaire'),
 (@EqA, N'alice.tremblay@creno.example',   N'Agent');

/* ── Bureaux ── */
-- Fuseaux : Montréal = heure de l'Est ; Îles-de-la-Madeleine = heure de l'Atlantique.
-- La colonne contient l'identifiant IANA de cette heure (un identifiant technique, jamais affiché).
-- Adresses FICTIVES (démonstration).
INSERT dbo.Bureaux (Code, Nom, FuseauHoraire, Adresse, HeureOuverture, HeureFermeture) VALUES
 (N'001', N'BSQ 001', N'America/Toronto', N'1500, rue Sainte-Catherine Est, bureau 200, Montréal (Québec) H2L 2H4', '08:30', '16:30'),
 (N'342', N'BSQ 342', N'America/Toronto', N'6800, boulevard Saint-Laurent, Montréal (Québec) H2S 3C9', '08:30', '16:30'),
 (N'215', N'BSQ 215', N'America/Halifax', N'120, chemin du Quai, Cap-aux-Meules, Îles-de-la-Madeleine (Québec) G4T 1B6', '08:30', '16:30');  -- heure de l'Atlantique

DECLARE @B001 int   = (SELECT Id FROM dbo.Bureaux WHERE Code = N'001');
DECLARE @B342 int = (SELECT Id FROM dbo.Bureaux WHERE Code = N'342');
DECLARE @B215 int = (SELECT Id FROM dbo.Bureaux WHERE Code = N'215');

/* ── Capacité par équipe et par bureau ── */
INSERT dbo.EquipeBureaux (EquipeId, BureauId, CapaciteMaxJour, SeuilDebordementPct) VALUES
 (@EqA, @B001,   8, 85), (@EqA, @B342, 10, 85), (@EqA, @B215, 6, 80),
 (@EqB, @B001,   6, 80), (@EqB, @B342,  8, 85), (@EqB, @B215, 5, 90);

/* ── Débordement : règles de proximité propres à chaque équipe ── */
INSERT dbo.BureauDebordement (EquipeId, BureauSourceId, BureauCibleId, Ordre) VALUES
 -- Équipe A : 001 <-> 342 sont voisins, 215 en dernier recours
 (@EqA, @B001,   @B342, 1), (@EqA, @B001,   @B215, 2),
 (@EqA, @B342, @B001,   1), (@EqA, @B342, @B215, 2),
 (@EqA, @B215, @B342, 1), (@EqA, @B215, @B001,   2),
 -- Équipe B : la clientèle déborde d'abord vers 215 depuis 001 et 342
 (@EqB, @B001,   @B215, 1), (@EqB, @B001,   @B342, 2),
 (@EqB, @B342, @B215, 1), (@EqB, @B342, @B001,   2),
 (@EqB, @B215, @B001,   1), (@EqB, @B215, @B342, 2);

/* ── Profils ── */
-- ModesPermis : 1 = virtuel (Teams), 2 = en personne, 3 = le client choisit.
INSERT dbo.Profils (EquipeId, Code, Nom, DureeMinutes, BufferAvantMinutes, BufferApresMinutes, ModesPermis) VALUES
 (@EqA, N'OE',               N'Objectif emploi',             60,  5, 10, 3),
 (@EqA, N'SUIVI_30',         N'Suivi de 30 minutes',         30,  0,  5, 1),
 (@EqA, N'ORIENTATION',      N'Orientation professionnelle', 45,  5,  5, 2),
 (@EqB, N'DEMANDE_AIDE',     N'Demande d''aide financière',  60, 10, 10, 2),
 (@EqB, N'REVISION_DOSSIER', N'Révision de dossier',         30,  0, 10, 1),
 (@EqB, N'INFO_GENERALE',    N'Information générale',        20,  0,  0, 3);

DECLARE @OE int = (SELECT Id FROM dbo.Profils WHERE EquipeId = @EqA AND Code = N'OE');
DECLARE @SuiviA int = (SELECT Id FROM dbo.Profils WHERE EquipeId = @EqA AND Code = N'SUIVI_30');
DECLARE @OrienA int = (SELECT Id FROM dbo.Profils WHERE EquipeId = @EqA AND Code = N'ORIENTATION');
DECLARE @DemB int  = (SELECT Id FROM dbo.Profils WHERE EquipeId = @EqB AND Code = N'DEMANDE_AIDE');
DECLARE @RevB int  = (SELECT Id FROM dbo.Profils WHERE EquipeId = @EqB AND Code = N'REVISION_DOSSIER');
DECLARE @InfoB int = (SELECT Id FROM dbo.Profils WHERE EquipeId = @EqB AND Code = N'INFO_GENERALE');

/* ── Agents (8) ── */
INSERT dbo.Agents (EntraUserId, NomComplet, BureauId) VALUES
 (N'alice.tremblay@creno.example',    N'Alice Tremblay',    @B001),
 (N'benoit.gagnon@creno.example',     N'Benoît Gagnon',     @B001),
 (N'chantal.roy@creno.example',       N'Chantal Roy',       @B001),
 (N'david.lavoie@creno.example',      N'David Lavoie',      @B342),
 (N'emilie.bouchard@creno.example',   N'Émilie Bouchard',   @B342),
 (N'francois.pelletier@creno.example',N'François Pelletier',@B342),
 (N'genevieve.cote@creno.example',    N'Geneviève Côté',    @B215),
 (N'hugo.fortin@creno.example',       N'Hugo Fortin',       @B215);

DECLARE @Alice int = (SELECT Id FROM dbo.Agents WHERE EntraUserId = N'alice.tremblay@creno.example');
DECLARE @Benoit int= (SELECT Id FROM dbo.Agents WHERE EntraUserId = N'benoit.gagnon@creno.example');
DECLARE @Chantal int=(SELECT Id FROM dbo.Agents WHERE EntraUserId = N'chantal.roy@creno.example');
DECLARE @David int = (SELECT Id FROM dbo.Agents WHERE EntraUserId = N'david.lavoie@creno.example');
DECLARE @Emilie int= (SELECT Id FROM dbo.Agents WHERE EntraUserId = N'emilie.bouchard@creno.example');
DECLARE @Francois int=(SELECT Id FROM dbo.Agents WHERE EntraUserId = N'francois.pelletier@creno.example');
DECLARE @Genevieve int=(SELECT Id FROM dbo.Agents WHERE EntraUserId = N'genevieve.cote@creno.example');
DECLARE @Hugo int  = (SELECT Id FROM dbo.Agents WHERE EntraUserId = N'hugo.fortin@creno.example');

/* ── Affectations agents <-> profils (Chantal, Émilie et Hugo sont partagés A/B) ── */
INSERT dbo.AgentProfils (AgentId, ProfilId, Priorite) VALUES
 (@Alice,     @OE,  10), (@Alice,     @SuiviA, 10),
 (@Benoit,    @OE,  20), (@Benoit,    @OrienA, 10),
 (@Chantal,   @SuiviA, 20), (@Chantal,   @DemB,   10), (@Chantal, @InfoB, 10),
 (@David,     @OE,  10), (@David,     @OrienA, 20),
 (@Emilie,    @OE,  30), (@Emilie,    @DemB,   10), (@Emilie,  @RevB,  10),
 (@Francois,  @RevB,   20), (@Francois,  @InfoB,  20),
 (@Genevieve, @OE,  10), (@Genevieve, @SuiviA, 10), (@Genevieve, @OrienA, 10),
 (@Hugo,      @SuiviA, 30), (@Hugo,      @DemB,   20), (@Hugo,    @InfoB, 30), (@Hugo, @RevB, 30);

/* ── Rendez-vous de démonstration : prochain jour ouvrable (heure de Québec) ── */
DECLARE @jour date = DATEADD(day, 1, CAST(SYSDATETIMEOFFSET() AT TIME ZONE N'Eastern Standard Time' AS date));
WHILE (DATEDIFF(day, '19000101', @jour) % 7) IN (5, 6)   -- 0 = lundi ... 5 = samedi, 6 = dimanche
    SET @jour = DATEADD(day, 1, @jour);

DECLARE @demo TABLE (EquipeId int, ProfilId int, BureauId int, AgentId int, Heure time(0), Minutes int, Client int);
INSERT @demo VALUES
 -- Équipe A / bureau 001 : 7 rendez-vous confirmés sur une capacité de 8 (87,5 % >= seuil de 85 %)
 (@EqA, @OE,  @B001, @Alice,    '09:00', 60, 1),
 (@EqA, @OE,  @B001, @Alice,    '10:30', 60, 2),
 (@EqA, @OE,  @B001, @Alice,    '13:30', 60, 3),
 (@EqA, @OE,  @B001, @Benoit,   '09:00', 60, 4),
 (@EqA, @OrienA, @B001, @Benoit,   '11:00', 45, 5),
 (@EqA, @OrienA, @B001, @Benoit,   '14:00', 45, 6),
 (@EqA, @SuiviA, @B001, @Chantal,  '10:00', 30, 7),
 -- Équipe B / bureau 001 : Chantal est partagée, son créneau de 14 h est donc aussi bloqué côté équipe A
 (@EqB, @DemB,   @B001, @Chantal,  '14:00', 60, 8);

INSERT dbo.RendezVous
    (Id, EquipeId, ProfilId, BureauDemandeId, BureauAssigneId, AgentId, EstDebordement,
     Mode, DebutUtc, FinUtc, ClientReferenceExterne, ClientNom, ClientCourriel, Statut, GraphEventId, TeamsJoinUrl)
SELECT
    NEWID(), d.EquipeId, d.ProfilId, d.BureauId, d.BureauId, d.AgentId, 0,
    CASE WHEN p.ModesPermis = 2 THEN 2 ELSE 1 END,
    SWITCHOFFSET(h.Local AT TIME ZONE N'Eastern Standard Time', 0),
    SWITCHOFFSET(DATEADD(minute, d.Minutes, h.Local) AT TIME ZONE N'Eastern Standard Time', 0),
    CONCAT(N'DEMO-', d.Client), CONCAT(N'Client démo ', d.Client), CONCAT(N'client', d.Client, N'@exemple.test'),
    N'Confirme', CONCAT(N'seed-event-', d.Client),
    CASE WHEN p.ModesPermis = 2 THEN NULL ELSE N'https://teams.microsoft.com/l/meetup-join/seed' END
FROM @demo d
JOIN dbo.Profils p ON p.Id = d.ProfilId
CROSS APPLY (SELECT DATEADD(second, DATEDIFF(second, CAST('00:00:00' AS time(0)), d.Heure), CAST(@jour AS datetime2(0))) AS Local) h;

COMMIT TRANSACTION;

PRINT N'Seed appliqué.';
