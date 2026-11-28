# Plan

> C# : [EngineTests.cs:39](../EngineTests.cs#L39) <!-- mdat:EngineTests.cs#EngineTests.Plan -->

Moteur de créneaux : heures d'ouverture au fuseau du bureau, buffers du profil, agents occupés, seuil de charge et débordement.
Le lundi 2026-03-09 est en heure d'été (UTC-4) : 09 h locale = 13 h UTC.

## Créneaux libres simples

``````yaml
scenario:
  RangeStart: "2026-03-09T13:00:00Z"
  RangeEnd: "2026-03-09T15:00:00Z"
  Profile: { Duree: 30 }
  Offices:
    - { Id: 1, Code: "001" }
  Agents:
    - { Id: 1, Office: 1 }
expected:
  verify:
    - type: match
      data:
        - "2026-03-09T13:00:00Z 001 debordement=false agents=1"
        - "2026-03-09T13:15:00Z 001 debordement=false agents=1"
        - "2026-03-09T13:30:00Z 001 debordement=false agents=1"
        - "2026-03-09T13:45:00Z 001 debordement=false agents=1"
        - "2026-03-09T14:00:00Z 001 debordement=false agents=1"
        - "2026-03-09T14:15:00Z 001 debordement=false agents=1"
        - "2026-03-09T14:30:00Z 001 debordement=false agents=1"
``````

## Buffers avant et après autour d'un rendez-vous existant

L'agent est occupé de 14 h à 15 h UTC ; le profil dure 30 min avec 5 min avant et 10 min après.
Le bloc de 13 h 30 (13 h 25 → 14 h 10) empiète sur l'occupation ; celui de 15 h (14 h 55 →) aussi.

``````yaml
scenario:
  RangeStart: "2026-03-09T13:00:00Z"
  RangeEnd: "2026-03-09T16:00:00Z"
  Profile: { Duree: 30, Avant: 5, Apres: 10 }
  Offices:
    - { Id: 1, Code: "001" }
  Agents:
    - { Id: 1, Office: 1 }
  Busy:
    1: ["2026-03-09T14:00:00Z/2026-03-09T15:00:00Z"]
expected:
  verify:
    - type: match
      data:
        - "2026-03-09T13:00:00Z 001 debordement=false agents=1"
        - "2026-03-09T13:15:00Z 001 debordement=false agents=1"
        - "2026-03-09T15:15:00Z 001 debordement=false agents=1"
        - "2026-03-09T15:30:00Z 001 debordement=false agents=1"
``````

## Buffer avant seul : le rendez-vous suivant doit laisser la marge

``````yaml
scenario:
  RangeStart: "2026-03-09T14:00:00Z"
  RangeEnd: "2026-03-09T15:30:00Z"
  Profile: { Duree: 30, Avant: 15 }
  Offices:
    - { Id: 1, Code: "001" }
  Agents:
    - { Id: 1, Office: 1 }
  Busy:
    1: ["2026-03-09T14:00:00Z/2026-03-09T14:30:00Z"]
expected:
  verify:
    - type: match
      data:
        - "2026-03-09T14:45:00Z 001 debordement=false agents=1"
        - "2026-03-09T15:00:00Z 001 debordement=false agents=1"
``````

## Bureau demandé au seuil de débordement : bascule vers le bureau voisin

001 est à 7/8 = 87,5 % pour un seuil de 85 %.

``````yaml
scenario:
  RangeStart: "2026-03-09T13:00:00Z"
  RangeEnd: "2026-03-09T14:00:00Z"
  Profile: { Duree: 30 }
  Offices:
    - { Id: 1, Code: "001", Cap: 8, Seuil: 85 }
    - { Id: 2, Code: "342", Cap: 10, Seuil: 85 }
  Agents:
    - { Id: 1, Office: 1 }
    - { Id: 2, Office: 2 }
  Confirmed:
    "1@2026-03-09": 7
expected:
  verify:
    - type: match
      data:
        - "2026-03-09T13:00:00Z 342 debordement=true agents=2"
        - "2026-03-09T13:15:00Z 342 debordement=true agents=2"
        - "2026-03-09T13:30:00Z 342 debordement=true agents=2"
``````

## Bureau demandé sous le seuil : pas de débordement

``````yaml
scenario:
  RangeStart: "2026-03-09T13:00:00Z"
  RangeEnd: "2026-03-09T14:00:00Z"
  Profile: { Duree: 30 }
  Offices:
    - { Id: 1, Code: "001", Cap: 8, Seuil: 85 }
    - { Id: 2, Code: "342", Cap: 10, Seuil: 85 }
  Agents:
    - { Id: 1, Office: 1 }
    - { Id: 2, Office: 2 }
  Confirmed:
    "1@2026-03-09": 6
expected:
  verify:
    - type: match
      data:
        - "2026-03-09T13:00:00Z 001 debordement=false agents=1"
        - "2026-03-09T13:15:00Z 001 debordement=false agents=1"
        - "2026-03-09T13:30:00Z 001 debordement=false agents=1"
``````

## La charge d'un autre jour ne déclenche pas le débordement

``````yaml
scenario:
  RangeStart: "2026-03-09T13:00:00Z"
  RangeEnd: "2026-03-09T13:30:00Z"
  Profile: { Duree: 30 }
  Offices:
    - { Id: 1, Code: "001", Cap: 8, Seuil: 85 }
    - { Id: 2, Code: "342" }
  Agents:
    - { Id: 1, Office: 1 }
    - { Id: 2, Office: 2 }
  Confirmed:
    "1@2026-03-10": 8
expected:
  verify:
    - type: match
      data:
        - "2026-03-09T13:00:00Z 001 debordement=false agents=1"
``````

## Aucun agent libre dans le bureau demandé : débordement créneau par créneau

L'agent 1 est occupé de 13 h à 13 h 30. Le créneau de 13 h 30 reste dans le bureau demandé.

``````yaml
scenario:
  RangeStart: "2026-03-09T13:00:00Z"
  RangeEnd: "2026-03-09T14:00:00Z"
  Profile: { Duree: 30 }
  Offices:
    - { Id: 1, Code: "001" }
    - { Id: 2, Code: "342" }
  Agents:
    - { Id: 1, Office: 1 }
    - { Id: 2, Office: 2 }
  Busy:
    1: ["2026-03-09T13:00:00Z/2026-03-09T13:30:00Z"]
expected:
  verify:
    - type: match
      data:
        - "2026-03-09T13:00:00Z 342 debordement=true agents=2"
        - "2026-03-09T13:15:00Z 342 debordement=true agents=2"
        - "2026-03-09T13:30:00Z 001 debordement=false agents=1"
``````

## Agent partagé entre deux équipes déjà réservé par l'autre équipe

Les agents 1 et 2 sont dans le même bureau ; l'agent 1 a un rendez-vous de l'autre équipe (même plage dans son calendrier).
Il n'est plus proposé : seul l'agent 2 reste libre.

``````yaml
scenario:
  RangeStart: "2026-03-09T13:00:00Z"
  RangeEnd: "2026-03-09T14:00:00Z"
  Profile: { Duree: 60 }
  Offices:
    - { Id: 1, Code: "001" }
  Agents:
    - { Id: 1, Office: 1 }
    - { Id: 2, Office: 1 }
  Busy:
    1: ["2026-03-09T13:00:00Z/2026-03-09T14:00:00Z"]
expected:
  verify:
    - type: match
      data:
        - "2026-03-09T13:00:00Z 001 debordement=false agents=2"
``````

## Tous les agents occupés et aucun bureau de débordement : aucun créneau

``````yaml
scenario:
  RangeStart: "2026-03-09T13:00:00Z"
  RangeEnd: "2026-03-09T14:00:00Z"
  Profile: { Duree: 60 }
  Offices:
    - { Id: 1, Code: "001" }
  Agents:
    - { Id: 1, Office: 1 }
    - { Id: 2, Office: 1 }
  Busy:
    1: ["2026-03-09T13:00:00Z/2026-03-09T14:00:00Z"]
    2: ["2026-03-09T12:00:00Z/2026-03-09T13:15:00Z"]
expected:
  verify:
    - type: match
      data: []
``````

## Ordre de débordement : le bureau sans agent est ignoré, le suivant est retenu

001 est plein (8/8), 342 n'a aucun agent lié au profil, 215 convient.

``````yaml
scenario:
  RangeStart: "2026-03-09T13:00:00Z"
  RangeEnd: "2026-03-09T13:30:00Z"
  Profile: { Duree: 30 }
  Offices:
    - { Id: 1, Code: "001", Cap: 8 }
    - { Id: 2, Code: "342" }
    - { Id: 3, Code: "215", Open: "09:00", Close: "16:00" }
  Agents:
    - { Id: 1, Office: 1 }
    - { Id: 3, Office: 3 }
  Confirmed:
    "1@2026-03-09": 8
expected:
  verify:
    - type: match
      data:
        - "2026-03-09T13:00:00Z 215 debordement=true agents=3"
``````

## Premier bureau de débordement lui aussi au seuil : on passe au suivant

``````yaml
scenario:
  RangeStart: "2026-03-09T13:00:00Z"
  RangeEnd: "2026-03-09T13:30:00Z"
  Profile: { Duree: 30 }
  Offices:
    - { Id: 1, Code: "001", Cap: 8 }
    - { Id: 2, Code: "342", Cap: 10 }
    - { Id: 3, Code: "215" }
  Agents:
    - { Id: 1, Office: 1 }
    - { Id: 2, Office: 2 }
    - { Id: 3, Office: 3 }
  Confirmed:
    "1@2026-03-09": 8
    "2@2026-03-09": 9
expected:
  verify:
    - type: match
      data:
        - "2026-03-09T13:00:00Z 215 debordement=true agents=3"
``````

## Bureau inactif ignoré

``````yaml
scenario:
  RangeStart: "2026-03-09T13:00:00Z"
  RangeEnd: "2026-03-09T13:30:00Z"
  Profile: { Duree: 30 }
  Offices:
    - { Id: 1, Code: "001", Actif: false }
    - { Id: 2, Code: "342" }
  Agents:
    - { Id: 1, Office: 1 }
    - { Id: 2, Office: 2 }
expected:
  verify:
    - type: match
      data:
        - "2026-03-09T13:00:00Z 342 debordement=true agents=2"
``````

## Fin de semaine exclue

Le samedi 2026-03-14 n'est pas un jour ouvrable.

``````yaml
scenario:
  RangeStart: "2026-03-14T14:00:00Z"
  RangeEnd: "2026-03-14T16:00:00Z"
  Profile: { Duree: 30 }
  Offices:
    - { Id: 1, Code: "001" }
  Agents:
    - { Id: 1, Office: 1 }
expected:
  verify:
    - type: match
      data: []
``````

## Délai minimum avant le rendez-vous

Rien avant 13 h 40 UTC ; le dernier créneau doit finir au plus tard à 14 h 30.

``````yaml
scenario:
  RangeStart: "2026-03-09T13:00:00Z"
  RangeEnd: "2026-03-09T14:30:00Z"
  NotBefore: "2026-03-09T13:40:00Z"
  Profile: { Duree: 30 }
  Offices:
    - { Id: 1, Code: "001" }
  Agents:
    - { Id: 1, Office: 1 }
expected:
  verify:
    - type: match
      data:
        - "2026-03-09T13:45:00Z 001 debordement=false agents=1"
        - "2026-03-09T14:00:00Z 001 debordement=false agents=1"
``````

## Changement d'heure : l'ouverture locale de 8 h 30 suit le décalage UTC

Vendredi 2026-03-06 (heure normale, UTC-5) : 8 h 30 = 13 h 30 UTC.
Lundi 2026-03-09 (heure d'été, UTC-4) : 8 h 30 = 12 h 30 UTC. Fermeture à 10 h, profil de 60 min.

``````yaml
scenario:
  RangeStart: "2026-03-06T00:00:00Z"
  RangeEnd: "2026-03-10T00:00:00Z"
  Granularity: 30
  Profile: { Duree: 60 }
  Offices:
    - { Id: 1, Code: "001", Open: "08:30", Close: "10:00" }
  Agents:
    - { Id: 1, Office: 1 }
expected:
  verify:
    - type: match
      data:
        - "2026-03-06T13:30:00Z 001 debordement=false agents=1"
        - "2026-03-06T14:00:00Z 001 debordement=false agents=1"
        - "2026-03-09T12:30:00Z 001 debordement=false agents=1"
        - "2026-03-09T13:00:00Z 001 debordement=false agents=1"
``````

## Saut du printemps : de 1 h à 5 h le jour du changement, il n'y a que 3 heures

Dimanche 2026-03-08 : 2 h devient 3 h. 1 h locale = 06 h UTC, 5 h locale = 09 h UTC.

``````yaml
scenario:
  RangeStart: "2026-03-08T00:00:00Z"
  RangeEnd: "2026-03-08T12:00:00Z"
  Granularity: 60
  OpenDays: [Monday, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday]
  Profile: { Duree: 60 }
  Offices:
    - { Id: 1, Code: "001", Open: "01:00", Close: "05:00" }
  Agents:
    - { Id: 1, Office: 1 }
expected:
  verify:
    - type: match
      data:
        - "2026-03-08T06:00:00Z 001 debordement=false agents=1"
        - "2026-03-08T07:00:00Z 001 debordement=false agents=1"
        - "2026-03-08T08:00:00Z 001 debordement=false agents=1"
``````

## Retour de l'automne : de 1 h à 5 h le jour du changement, il y a 5 heures

Dimanche 2026-11-01 : 2 h redevient 1 h. 1 h locale (première occurrence, heure d'été) = 05 h UTC, 5 h locale = 10 h UTC.

``````yaml
scenario:
  RangeStart: "2026-11-01T04:00:00Z"
  RangeEnd: "2026-11-01T14:00:00Z"
  Granularity: 60
  OpenDays: [Monday, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday]
  Profile: { Duree: 60 }
  Offices:
    - { Id: 1, Code: "001", Open: "01:00", Close: "05:00" }
  Agents:
    - { Id: 1, Office: 1 }
expected:
  verify:
    - type: match
      data:
        - "2026-11-01T05:00:00Z 001 debordement=false agents=1"
        - "2026-11-01T06:00:00Z 001 debordement=false agents=1"
        - "2026-11-01T07:00:00Z 001 debordement=false agents=1"
        - "2026-11-01T08:00:00Z 001 debordement=false agents=1"
        - "2026-11-01T09:00:00Z 001 debordement=false agents=1"
``````

## Îles-de-la-Madeleine : heure de l'Atlantique, 8 h 30 locale = 12 h 30 UTC en hiver

Mardi 2026-12-01 : Montréal est à UTC-5, les Îles-de-la-Madeleine à UTC-4. Fermeture à 10 h, profil de 60 min.

``````yaml
scenario:
  RangeStart: "2026-12-01T00:00:00Z"
  RangeEnd: "2026-12-02T00:00:00Z"
  Granularity: 30
  Profile: { Duree: 60 }
  Offices:
    - { Id: 1, Code: "215", Tz: "America/Halifax", Open: "08:30", Close: "10:00" }
  Agents:
    - { Id: 1, Office: 1 }
expected:
  verify:
    - type: match
      data:
        - "2026-12-01T12:30:00Z 215 debordement=false agents=1"
        - "2026-12-01T13:00:00Z 215 debordement=false agents=1"
``````

## Deux fuseaux : Montréal demandé, les Îles-de-la-Madeleine ouvrent une heure plus tôt (UTC)

Montréal ouvre à 13 h 30 UTC, les Îles à 12 h 30 UTC. Les créneaux de 12 h 30 et 13 h 00 UTC n'existent qu'aux Îles (débordement) ;
à 13 h 30 UTC, le bureau demandé (Montréal) a priorité même si les Îles sont libres aussi.

``````yaml
scenario:
  RangeStart: "2026-12-01T12:00:00Z"
  RangeEnd: "2026-12-01T14:30:00Z"
  Granularity: 30
  Profile: { Duree: 60 }
  Offices:
    - { Id: 1, Code: "001", Tz: "America/Toronto" }
    - { Id: 2, Code: "215", Tz: "America/Halifax" }
  Agents:
    - { Id: 1, Office: 1 }
    - { Id: 2, Office: 2 }
expected:
  verify:
    - type: match
      data:
        - "2026-12-01T12:30:00Z 215 debordement=true agents=2"
        - "2026-12-01T13:00:00Z 215 debordement=true agents=2"
        - "2026-12-01T13:30:00Z 001 debordement=false agents=1"
``````

## Deux fuseaux : le jour d'un bureau suit SON fuseau pour la charge (débordement)

La charge de Montréal (7 sur 8) est comptée pour le jour local de Montréal : les Îles-de-la-Madeleine, sous leur seuil, reçoivent la demande.

``````yaml
scenario:
  RangeStart: "2026-12-01T12:00:00Z"
  RangeEnd: "2026-12-01T14:30:00Z"
  Granularity: 30
  Profile: { Duree: 60 }
  Offices:
    - { Id: 1, Code: "001", Tz: "America/Toronto", Cap: 8, Seuil: 85 }
    - { Id: 2, Code: "215", Tz: "America/Halifax" }
  Agents:
    - { Id: 1, Office: 1 }
    - { Id: 2, Office: 2 }
  Confirmed:
    "1@2026-12-01": 7
expected:
  verify:
    - type: match
      data:
        - "2026-12-01T12:30:00Z 215 debordement=true agents=2"
        - "2026-12-01T13:00:00Z 215 debordement=true agents=2"
        - "2026-12-01T13:30:00Z 215 debordement=true agents=2"
``````

## Jour férié : aucun créneau ce jour-là, les autres jours restent ouverts

Le lundi 2026-03-09 est fermé (jour férié) : seuls les créneaux du mardi 10 (08 h 30 locale = 12 h 30 UTC) sont proposés.

``````yaml
scenario:
  RangeStart: "2026-03-09T13:00:00Z"
  RangeEnd: "2026-03-10T14:00:00Z"
  Granularity: 30
  Fermes: ["2026-03-09"]
  Profile: { Duree: 30 }
  Offices:
    - { Id: 1, Code: "001" }
  Agents:
    - { Id: 1, Office: 1 }
expected:
  verify:
    - type: match
      data:
        - "2026-03-10T12:30:00Z 001 debordement=false agents=1"
        - "2026-03-10T13:00:00Z 001 debordement=false agents=1"
        - "2026-03-10T13:30:00Z 001 debordement=false agents=1"
``````
