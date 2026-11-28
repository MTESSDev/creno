# Créno

Plateforme de réservation (remplace Microsoft Bookings) : .NET 10, SQL Server, Microsoft Graph, Vue 3, UTD 5.1.

> **Pensé et développé spécifiquement pour les besoins gouvernementaux.**
> Créno n'est pas un outil de réservation générique : il répond aux réalités d'une organisation publique qui compte plusieurs lignes d'affaires et plusieurs bureaux.
>
> - **Plusieurs équipes (lignes d'affaires) sur les mêmes bureaux et les mêmes agents** : chaque gestionnaire ne voit et ne modifie que son équipe, tandis que le calendrier Outlook de l'agent reste la seule source de vérité, pour éviter les doubles réservations entre équipes.
> - **Gestion de la charge par bureau** : capacité par jour, seuil de débordement et règles de proximité propres à chaque équipe, avec bascule automatique vers un bureau voisin, annoncée clairement au citoyen avant la confirmation.
> - **Bureaux de Montréal et des Îles-de-la-Madeleine** : les heures d'ouverture suivent le fuseau de chaque bureau (heure de l'Est ou de l'Atlantique), changements d'heure compris.
> - **Rendez-vous virtuels ou en personne** : chaque profil offre un mode (ou les deux, au choix du citoyen). Virtuel : événement Outlook et rencontre Teams créés directement dans le calendrier de l'agent, sans copie de données ailleurs. En personne : adresse du bureau dans l'événement et à la confirmation ; le citoyen n'est jamais redirigé vers un autre bureau, car le débordement ne s'applique qu'au virtuel.
> - **Aucun accès public direct** : le citoyen passe par le portail de l'organisation, dont le serveur (BFF) porte l'authentification et l'identité ; le widget n'a ni secret ni accès à l'API.
> - **Interface au système de design gouvernemental (UTD)**, pour une apparence et une accessibilité cohérentes avec les autres services en ligne.
> - **Hors portée volontaire** : l'envoi des courriels et des rappels et la synchronisation avec les systèmes internes sont laissés à un orchestrateur externe.

| Dossier | Contenu |
|---|---|
| `src/Creno.Api` | API Minimal APIs en **Vertical Slice** : un fichier par cas d'usage dans `Features/`, code partagé dans `Common/` |
| `src/Creno.DemoPortalBff` | BFF du portail de démonstration : session simulée, proxy `/portal-bff/creno/*`, identité du client ajoutée côté serveur |
| `tests/Creno.Tests` | Tests TUnit + mdAT 2 (cas dans `Tests/*.md`) |
| `database/` | Schéma, seed et script d'application (`apply.ps1`) |
| `frontend/` | Monorepo npm : `packages/shared` (types + client HTTP), `packages/creno-widget` (`<creno-widget>`), `apps/admin-dashboard`, `apps/demo-portal` |

## Aperçu

### Widget `<creno-widget>` (portail du client)

Trois volets inspirés des outils de prise de rendez-vous en ligne : informations (durée, mode virtuel ou en personne avec l'adresse, fuseau), calendrier du mois avec les jours disponibles en surbrillance, puis les heures du jour. Les couleurs et composants sont ceux d'UTD.

![Widget : calendrier et heures du jour](docs/images/widget-calendrier.png)

Quand le bureau demandé est plein, le créneau d'un bureau voisin est proposé et clairement signalé **avant** la confirmation :

![Widget : confirmation d'un rendez-vous en débordement](docs/images/widget-confirmation-debordement.png)

![Widget : rendez-vous confirmé, lien Teams et annulation](docs/images/widget-confirme.png)

Les heures sont affichées au fuseau du bureau demandé (Montréal : heure de l'Est ; Îles-de-la-Madeleine : heure de l'Atlantique) :

![Widget : bureau des Îles-de-la-Madeleine](docs/images/widget-iles-de-la-madeleine.png)

### Dashboard de gestion (par équipe)

Suivi de la charge par bureau, avec alerte quand le seuil de débordement est atteint :

![Dashboard : suivi](docs/images/dashboard-suivi.png)

Configuration de la capacité, du seuil et de l'ordre de débordement de chaque bureau :

![Dashboard : bureaux](docs/images/dashboard-bureaux.png)

Affectation des agents à un profil, conçue pour des centaines d'agents : listes paginées côté serveur (affectés et disponibles), recherche par nom ou courriel, filtre par bureau, sélection et ajout/retrait par lots, ajout de tous les agents d'un bureau en une confirmation :

![Dashboard : affectation des agents](docs/images/dashboard-profils-agents.png)

Statistiques de répartition par bureau, profil, agent et jour :

![Dashboard : statistiques](docs/images/dashboard-statistiques.png)

> Captures réalisées avec les composants UTD 5.0.0 (la 5.1.0b n'est pas publiée sur jsDelivr) et le Graph simulé.

## Démarrer en local

```powershell
.\database\apply.ps1 -Reset          # base LocalDB « Creno » + données de démonstration
.\scripts\dev-api.ps1                # API sur http://localhost:5006 (Auth:Mode=Dev, Graph simulé)
cd frontend; npm install; npm run dev:admin   # dashboard sur http://localhost:5173

# Portail de démonstration + widget (API sur 5006, BFF sur 5007, portail sur 5174)
npm run build -w @creno/widget                # bundle autonome : packages/creno-widget/dist/creno-widget.js
dotnet run --project src/Creno.DemoPortalBff --no-launch-profile --urls http://localhost:5007   # ASPNETCORE_ENVIRONMENT=Development
npm run dev -w @creno/demo-portal             # http://localhost:5174

dotnet test --project tests/Creno.Tests       # 42 tests
sqlcmd -S "(localdb)\MSSQLLocalDB" -d Creno -E -C -I -i database_charge_agents.sql   # optionnel : +800 agents pour tester le volume
npm test -w @creno/widget                     # 7 tests du calendrier
```

Utilisateurs de développement du dashboard (en-tête `X-Dev-User`, bouton dans le bandeau) :
`gestionnaire.a@creno.example`, `gestionnaire.b@creno.example`, `directeur@creno.example` (les deux équipes),
`alice.tremblay@creno.example` (agent de l'équipe A, lecture seule). Clé API de développement pour `/api/*` : voir `appsettings.Development.json`.

Clients du portail de démonstration : CLI-1001 (Marie Tremblay), CLI-1002, CLI-1003. Les exemples utilisent `EQUIPE_A`, le profil `OE` et le bureau `001`.

Windows ARM64 : LocalDB est x64, l'API (ARM64) ne peut pas s'y connecter par la chaîne habituelle ; `scripts/dev-api.ps1` passe par le canal nommé.

## UTD (système de design)

Le dashboard charge UTD par **un seul** `<script src>` classique (jamais par `import`), depuis `VITE_UTD_BASE`
(dossier `dist` d'UTD : `css/ fonts/ images/ js/` côte à côte). Voir `frontend/apps/admin-dashboard/.env`.

- `.env` : UTD **5.1.0b** (version visée, selon le skill UTD).
- La 5.1.0b n'est **pas publiée sur jsDelivr** (404) ; seule la 5.0.0 l'est. Pour travailler, copier le `dist` de la 5.1.0b dans `public/utd/`
  et définir `VITE_UTD_BASE=/utd` dans `.env.local` (non versionné), ou pointer vers un CDN interne.

## Règles métier clés

- Calendrier Outlook = seule source de vérité : un agent partagé entre équipes est verrouillé globalement (`sp_getapplock` + index unique filtré).
- Débordement par créneau : bureau demandé si sa charge du jour est sous le seuil et qu'un agent est libre, sinon premier bureau de la liste de l'équipe qui convient.
- Attribution équitable de l'agent : parmi les agents libres, celui qui a le moins de rendez-vous ce jour-là, puis cette semaine, puis dans les 14 jours qui entourent le créneau, puis le moins récemment servi (rotation), et seulement ensuite la priorité du profil. Tous les rendez-vous de l'agent comptent, quelle que soit l'équipe. Des tests simulent des mois de réservations pour vérifier qu'aucun agent n'est favorisé.
- Tout est stocké en UTC ; l'heure s'affiche au fuseau du bureau. Les bureaux sont à Montréal (heure de l'Est) ou aux Îles-de-la-Madeleine (heure de l'Atlantique) ; dans le seed, le bureau 215 est aux Îles. La colonne `Bureaux.FuseauHoraire` contient l'identifiant IANA exigé par .NET et les navigateurs ; il n'est jamais affiché (l'interface montre « Montréal » ou « Îles-de-la-Madeleine »).
- Aucun envoi de courriel/SMS ici : hors portée (orchestrateur externe).
