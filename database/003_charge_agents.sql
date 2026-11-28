/*
  Créno — jeu de données de charge (OPTIONNEL, développement seulement) :
  ajoute 800 agents fictifs répartis sur les bureaux et affecte les 600 premiers au profil OE de l'équipe A,
  pour valider les écrans d'affectation avec un volume réaliste.

  sqlcmd -S "(localdb)\MSSQLLocalDB" -d Creno -E -C -I -i database\003_charge_agents.sql
  Rejouable : ne fait rien si les agents « charge.* » existent déjà.
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

IF EXISTS (SELECT 1 FROM dbo.Agents WHERE EntraUserId LIKE N'charge.%')
BEGIN
    PRINT N'Jeu de charge déjà présent.';
    RETURN;
END;

DECLARE @bureaux TABLE (Rang int IDENTITY(1,1), Id int);
INSERT @bureaux (Id) SELECT Id FROM dbo.Bureaux ORDER BY Id;
DECLARE @nbBureaux int = (SELECT COUNT(*) FROM @bureaux);

DECLARE @prenoms TABLE (Rang int IDENTITY(0,1), Nom nvarchar(50));
INSERT @prenoms (Nom) VALUES (N'Alexandre'),(N'Béatrice'),(N'Camille'),(N'Daniel'),(N'Élise'),(N'Félix'),(N'Gabrielle'),(N'Hubert'),(N'Isabelle'),(N'Jérôme'),
    (N'Karine'),(N'Louis'),(N'Mélanie'),(N'Nicolas'),(N'Océane'),(N'Patrick'),(N'Québec'),(N'Raphaël'),(N'Sandra'),(N'Thomas');
DECLARE @noms TABLE (Rang int IDENTITY(0,1), Nom nvarchar(50));
INSERT @noms (Nom) VALUES (N'Lefebvre'),(N'Morin'),(N'Bergeron'),(N'Lapointe'),(N'Girard'),(N'Fortier'),(N'Gauthier'),(N'Ouellet'),(N'Poirier'),(N'Caron'),
    (N'Nadeau'),(N'Leclerc'),(N'Martel'),(N'Savard'),(N'Boucher'),(N'Perron'),(N'Dubé'),(N'Simard'),(N'Cyr'),(N'Landry'),(N'Arsenault'),(N'Bourque'),(N'Deraspe'),(N'Hébert'),(N'Lévesque');

;WITH n AS (SELECT TOP (800) ROW_NUMBER() OVER (ORDER BY (SELECT 1)) AS i FROM sys.all_objects a CROSS JOIN sys.all_objects b)
INSERT dbo.Agents (EntraUserId, NomComplet, BureauId)
SELECT CONCAT(N'charge.', RIGHT(CONCAT(N'000', n.i), 3), N'@creno.example'),
       CONCAT((SELECT Nom FROM @prenoms WHERE Rang = n.i % 20), N' ', (SELECT Nom FROM @noms WHERE Rang = (n.i / 20 + n.i) % 25), N' ', n.i),
       (SELECT Id FROM @bureaux WHERE Rang = (n.i % @nbBureaux) + 1)
FROM n;

DECLARE @oe int = (SELECT p.Id FROM dbo.Profils p JOIN dbo.Equipes e ON e.Id = p.EquipeId WHERE e.Code = N'EQUIPE_A' AND p.Code = N'OE');
INSERT dbo.AgentProfils (AgentId, ProfilId, Priorite)
SELECT TOP (600) a.Id, @oe, 100 FROM dbo.Agents a WHERE a.EntraUserId LIKE N'charge.%' ORDER BY a.Id;

PRINT N'800 agents ajoutés, 600 affectés au profil OE (équipe A).';
