# `<creno-widget>`

Web Component de prise de rendez-vous, à intégrer dans un portail. **Il ne parle jamais à Creno.Api** : toutes ses requêtes passent par le BFF du portail hôte (`proxy-base-url`), qui porte l'authentification, la clé API et l'identité du client.

![Calendrier et heures du jour](../../../docs/images/widget-calendrier.png)

![Confirmation avec débordement vers un bureau voisin](../../../docs/images/widget-confirmation-debordement.png)

## Intégration

```html
<!-- Page hôte : UTD 5.1 (CSS dans <head>, un seul script en fin de body), puis le widget -->
<script src="/js/utd-webcomponents.min.js"></script>
<script src="/creno-widget.js"></script>

<creno-widget
  proxy-base-url="/portal-bff/creno"
  equipe-code="EQUIPE_A"
  profil-code="OE"
  bureau-code="001"></creno-widget>
```

Présentation en trois volets (informations, calendrier du mois, heures du jour) puis confirmation. Le mode virtuel (Microsoft Teams) est indiqué dès le choix et à la confirmation.
Toutes les heures sont affichées dans le fuseau du bureau demandé ; si un débordement envoie le rendez-vous à un bureau d'un autre fuseau, son heure locale est précisée à la confirmation.

Sans Shadow DOM (light DOM) : le widget hérite du CSS UTD de la page et emploie ses composants `utd-*`. La page hôte doit donc charger UTD **avant** le widget.

## Attributs

| Attribut | Obligatoire | Description |
|---|---|---|
| `proxy-base-url` | oui | Préfixe du BFF (ex. `/portal-bff/creno`). Routes appelées : `GET /disponibilites`, `POST /reservations`, `DELETE /reservations/{id}`. |
| `equipe-code`, `profil-code`, `bureau-code` | oui | Équipe, profil et bureau demandé. |
| `titre` | non | Titre du volet d'information (« Prendre rendez-vous » par défaut). |
| `description` | non | Texte libre sous le titre (ex. nom du service). |
| `mois-horizon` | non (3) | Nombre de mois proposés à partir du mois courant. |
| `fuseau-horaire` | non | Fuseau de départ seulement : dès la première réponse, c'est le fuseau du **bureau demandé** (Montréal ou Îles-de-la-Madeleine) qui fait foi. |
| `tag-titre` | non (`h2`) | Balise du titre, selon la hiérarchie de titres de la page hôte. |

## Événements (natifs, `bubbles`)

| Événement | `detail` |
|---|---|
| `creno-confirmed` | `bookingId`, `equipeCode`, `profilCode`, `debutUtc`, `finUtc`, `bureauAssigne` (`id`, `code`, `nom`), `estDebordement`, `teamsJoinUrl` |
| `creno-cancelled` | `bookingId` |
| `creno-error` | `phase` (`disponibilites`, `reservation`, `annulation`), `status`, `titre`, `detail` |

Le widget n'affiche jamais le nom de l'agent. Quand `estDebordement` est vrai, il affiche un bandeau indiquant le bureau voisin retenu **avant** la confirmation.

## Contrat attendu du BFF

Le BFF reçoit `{ equipeCode, profilCode, bureauCode, debutUtc }` et ajoute côté serveur la référence, le nom et le courriel du client. Les écritures portent l'en-tête `X-Requested-With: creno-widget`. Un 401 affiche « Connexion requise ». Un exemple complet : `src/Creno.DemoPortalBff`.

## Build

```powershell
npm run build -w @creno/widget   # -> dist/creno-widget.js (un seul fichier, Vue et styles inclus)
npm test -w @creno/widget        # calendrier : mois, fuseaux, changements d'heure
```
