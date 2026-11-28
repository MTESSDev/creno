/*
  Créno — schéma SQL Server.
  Idempotent : peut être rejoué sur une base vide ou déjà initialisée (CREATE ... IF NOT EXISTS).
  Toutes les dates sont stockées en UTC (datetimeoffset).
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;
GO

/* ───────────── Equipes (lignes d'affaires) ───────────── */
IF OBJECT_ID(N'dbo.Equipes', N'U') IS NULL
CREATE TABLE dbo.Equipes
(
    Id             int           IDENTITY(1,1) NOT NULL CONSTRAINT PK_Equipes PRIMARY KEY,
    Code           nvarchar(50)  NOT NULL,
    Nom            nvarchar(200) NOT NULL,
    LigneAffaires  nvarchar(200) NOT NULL,
    Actif          bit           NOT NULL CONSTRAINT DF_Equipes_Actif DEFAULT (1),
    CONSTRAINT UQ_Equipes_Code UNIQUE (Code)
);
GO

/* ───────────── EquipeMembres (droits du dashboard) ───────────── */
IF OBJECT_ID(N'dbo.EquipeMembres', N'U') IS NULL
CREATE TABLE dbo.EquipeMembres
(
    EquipeId     int           NOT NULL,
    EntraUserId  nvarchar(256) NOT NULL,   -- UPN / courriel (claim preferred_username)
    Role         nvarchar(20)  NOT NULL,
    CONSTRAINT PK_EquipeMembres PRIMARY KEY (EquipeId, EntraUserId),
    CONSTRAINT FK_EquipeMembres_Equipes FOREIGN KEY (EquipeId) REFERENCES dbo.Equipes (Id),
    CONSTRAINT CK_EquipeMembres_Role CHECK (Role IN (N'Gestionnaire', N'Agent'))
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EquipeMembres_EntraUserId')
CREATE INDEX IX_EquipeMembres_EntraUserId ON dbo.EquipeMembres (EntraUserId) INCLUDE (Role);
GO

/* ───────────── Bureaux (entités physiques partagées) ───────────── */
IF OBJECT_ID(N'dbo.Bureaux', N'U') IS NULL
CREATE TABLE dbo.Bureaux
(
    Id              int           IDENTITY(1,1) NOT NULL CONSTRAINT PK_Bureaux PRIMARY KEY,
    Code            nvarchar(50)  NOT NULL,
    Nom             nvarchar(200) NOT NULL,
    FuseauHoraire   nvarchar(100) NOT NULL CONSTRAINT DF_Bureaux_Fuseau DEFAULT (N'America/Toronto'),  -- identifiant IANA de l'heure de Montréal (Est) ou des Îles-de-la-Madeleine (Atlantique)
    Adresse         nvarchar(300) NULL,   -- adresse où le client se présente (rencontre en personne) ; NULL = le bureau ne reçoit pas en personne
    HeureOuverture  time(0)       NOT NULL,
    HeureFermeture  time(0)       NOT NULL,
    Actif           bit           NOT NULL CONSTRAINT DF_Bureaux_Actif DEFAULT (1),
    CONSTRAINT UQ_Bureaux_Code UNIQUE (Code),
    CONSTRAINT CK_Bureaux_Heures CHECK (HeureOuverture < HeureFermeture)
);
GO

/* ───────────── EquipeBureaux (capacité d'une équipe dans un bureau) ───────────── */
IF OBJECT_ID(N'dbo.EquipeBureaux', N'U') IS NULL
CREATE TABLE dbo.EquipeBureaux
(
    EquipeId             int NOT NULL,
    BureauId             int NOT NULL,
    CapaciteMaxJour      int NOT NULL,
    SeuilDebordementPct  int NOT NULL CONSTRAINT DF_EquipeBureaux_Seuil DEFAULT (85),
    Actif                bit NOT NULL CONSTRAINT DF_EquipeBureaux_Actif DEFAULT (1),
    CONSTRAINT PK_EquipeBureaux PRIMARY KEY (EquipeId, BureauId),
    CONSTRAINT FK_EquipeBureaux_Equipes FOREIGN KEY (EquipeId) REFERENCES dbo.Equipes (Id),
    CONSTRAINT FK_EquipeBureaux_Bureaux FOREIGN KEY (BureauId) REFERENCES dbo.Bureaux (Id),
    CONSTRAINT CK_EquipeBureaux_Capacite CHECK (CapaciteMaxJour > 0),
    CONSTRAINT CK_EquipeBureaux_Seuil CHECK (SeuilDebordementPct BETWEEN 1 AND 100)
);
GO

/* ───────────── BureauDebordement (règles de proximité par équipe) ───────────── */
IF OBJECT_ID(N'dbo.BureauDebordement', N'U') IS NULL
CREATE TABLE dbo.BureauDebordement
(
    EquipeId        int NOT NULL,
    BureauSourceId  int NOT NULL,
    BureauCibleId   int NOT NULL,
    Ordre           int NOT NULL,
    CONSTRAINT PK_BureauDebordement PRIMARY KEY (EquipeId, BureauSourceId, BureauCibleId),
    CONSTRAINT UQ_BureauDebordement_Ordre UNIQUE (EquipeId, BureauSourceId, Ordre),
    CONSTRAINT FK_BureauDebordement_Equipes FOREIGN KEY (EquipeId) REFERENCES dbo.Equipes (Id),
    CONSTRAINT FK_BureauDebordement_Source FOREIGN KEY (BureauSourceId) REFERENCES dbo.Bureaux (Id),
    CONSTRAINT FK_BureauDebordement_Cible FOREIGN KEY (BureauCibleId) REFERENCES dbo.Bureaux (Id),
    CONSTRAINT CK_BureauDebordement_Distincts CHECK (BureauSourceId <> BureauCibleId)
);
GO

/* ───────────── Profils (types de rendez-vous d'une équipe) ───────────── */
IF OBJECT_ID(N'dbo.Profils', N'U') IS NULL
CREATE TABLE dbo.Profils
(
    Id                  int           IDENTITY(1,1) NOT NULL CONSTRAINT PK_Profils PRIMARY KEY,
    EquipeId            int           NOT NULL,
    Code                nvarchar(50)  NOT NULL,
    Nom                 nvarchar(200) NOT NULL,
    DureeMinutes        int           NOT NULL,
    BufferAvantMinutes  int           NOT NULL CONSTRAINT DF_Profils_BufAvant DEFAULT (0),
    BufferApresMinutes  int           NOT NULL CONSTRAINT DF_Profils_BufApres DEFAULT (0),
    ModesPermis         int           NOT NULL CONSTRAINT DF_Profils_Modes DEFAULT (1),  -- masque de bits : 1 = virtuel (Teams), 2 = en personne ; 3 = le client choisit
    Actif               bit           NOT NULL CONSTRAINT DF_Profils_Actif DEFAULT (1),
    CONSTRAINT FK_Profils_Equipes FOREIGN KEY (EquipeId) REFERENCES dbo.Equipes (Id),
    CONSTRAINT UQ_Profils_Equipe_Code UNIQUE (EquipeId, Code),
    CONSTRAINT CK_Profils_Duree CHECK (DureeMinutes > 0),
    CONSTRAINT CK_Profils_Buffers CHECK (BufferAvantMinutes >= 0 AND BufferApresMinutes >= 0)
);
GO

/* ───────────── Agents (transversaux, toutes équipes) ───────────── */
IF OBJECT_ID(N'dbo.Agents', N'U') IS NULL
CREATE TABLE dbo.Agents
(
    Id           int           IDENTITY(1,1) NOT NULL CONSTRAINT PK_Agents PRIMARY KEY,
    EntraUserId  nvarchar(256) NOT NULL,   -- UPN / courriel de la boîte Outlook
    NomComplet   nvarchar(200) NOT NULL,
    BureauId     int           NOT NULL,
    Actif        bit           NOT NULL CONSTRAINT DF_Agents_Actif DEFAULT (1),
    CONSTRAINT UQ_Agents_EntraUserId UNIQUE (EntraUserId),
    CONSTRAINT FK_Agents_Bureaux FOREIGN KEY (BureauId) REFERENCES dbo.Bureaux (Id)
);
GO

/* ───────────── AgentProfils (N:N) ───────────── */
IF OBJECT_ID(N'dbo.AgentProfils', N'U') IS NULL
CREATE TABLE dbo.AgentProfils
(
    AgentId   int NOT NULL,
    ProfilId  int NOT NULL,
    Priorite  int NOT NULL CONSTRAINT DF_AgentProfils_Priorite DEFAULT (100),
    CONSTRAINT PK_AgentProfils PRIMARY KEY (AgentId, ProfilId),
    CONSTRAINT FK_AgentProfils_Agents FOREIGN KEY (AgentId) REFERENCES dbo.Agents (Id),
    CONSTRAINT FK_AgentProfils_Profils FOREIGN KEY (ProfilId) REFERENCES dbo.Profils (Id)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AgentProfils_ProfilId')
CREATE INDEX IX_AgentProfils_ProfilId ON dbo.AgentProfils (ProfilId) INCLUDE (AgentId, Priorite);
GO

/* ───────────── RendezVous ───────────── */
IF OBJECT_ID(N'dbo.RendezVous', N'U') IS NULL
CREATE TABLE dbo.RendezVous
(
    Id                       uniqueidentifier NOT NULL CONSTRAINT PK_RendezVous PRIMARY KEY,
    EquipeId                 int              NOT NULL,
    ProfilId                 int              NOT NULL,
    BureauDemandeId          int              NOT NULL,
    BureauAssigneId          int              NOT NULL,
    AgentId                  int              NOT NULL,
    EstDebordement           bit              NOT NULL,
    Mode                     int              NOT NULL CONSTRAINT DF_RendezVous_Mode DEFAULT (1),  -- 1 = virtuel (Teams), 2 = en personne au bureau assigné
    DebutUtc                 datetimeoffset(0) NOT NULL,
    FinUtc                   datetimeoffset(0) NOT NULL,
    ClientReferenceExterne   nvarchar(200)    NOT NULL,
    ClientNom                nvarchar(200)    NOT NULL,
    ClientCourriel           nvarchar(256)    NOT NULL,
    Statut                   nvarchar(20)     NOT NULL,
    GraphEventId             nvarchar(512)    NULL,
    TeamsJoinUrl             nvarchar(2000)   NULL,
    DateCreationUtc          datetimeoffset(0) NOT NULL CONSTRAINT DF_RendezVous_Creation DEFAULT (SYSDATETIMEOFFSET()),
    CONSTRAINT FK_RendezVous_Equipes FOREIGN KEY (EquipeId) REFERENCES dbo.Equipes (Id),
    CONSTRAINT FK_RendezVous_Profils FOREIGN KEY (ProfilId) REFERENCES dbo.Profils (Id),
    CONSTRAINT FK_RendezVous_BureauDemande FOREIGN KEY (BureauDemandeId) REFERENCES dbo.Bureaux (Id),
    CONSTRAINT FK_RendezVous_BureauAssigne FOREIGN KEY (BureauAssigneId) REFERENCES dbo.Bureaux (Id),
    CONSTRAINT FK_RendezVous_Agents FOREIGN KEY (AgentId) REFERENCES dbo.Agents (Id),
    CONSTRAINT CK_RendezVous_Statut CHECK (Statut IN (N'EnCours', N'Confirme', N'Annule')),
    CONSTRAINT CK_RendezVous_Plage CHECK (FinUtc > DebutUtc)
);
GO

/* Anti double-booking global sur l'agent (toutes équipes confondues) :
   filet de sécurité de la base ; le chevauchement complet est vérifié sous sp_getapplock. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RendezVous_Agent_Debut_Actif')
CREATE UNIQUE INDEX UX_RendezVous_Agent_Debut_Actif
    ON dbo.RendezVous (AgentId, DebutUtc)
    WHERE Statut <> N'Annule';
GO

/* Calcul de charge (équipe, bureau assigné, jour) et recherche de chevauchement. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_RendezVous_Charge')
CREATE INDEX IX_RendezVous_Charge
    ON dbo.RendezVous (EquipeId, BureauAssigneId, DebutUtc)
    INCLUDE (Statut, AgentId, EstDebordement);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_RendezVous_Agent_Plage')
CREATE INDEX IX_RendezVous_Agent_Plage
    ON dbo.RendezVous (AgentId, DebutUtc, FinUtc)
    INCLUDE (Statut);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_RendezVous_ClientReference')
CREATE INDEX IX_RendezVous_ClientReference
    ON dbo.RendezVous (ClientReferenceExterne)
    INCLUDE (Statut, DebutUtc);
GO

/* ───────────── Mise à niveau d'une base créée avant le mode « en personne » (sans effet sur une base neuve) ───────────── */
IF COL_LENGTH(N'dbo.Bureaux', N'Adresse') IS NULL
    ALTER TABLE dbo.Bureaux ADD Adresse nvarchar(300) NULL;
GO
IF COL_LENGTH(N'dbo.Profils', N'ModesPermis') IS NULL
    ALTER TABLE dbo.Profils ADD ModesPermis int NOT NULL CONSTRAINT DF_Profils_Modes DEFAULT (1);
GO
IF COL_LENGTH(N'dbo.RendezVous', N'Mode') IS NULL
    ALTER TABLE dbo.RendezVous ADD Mode int NOT NULL CONSTRAINT DF_RendezVous_Mode DEFAULT (1);
GO
