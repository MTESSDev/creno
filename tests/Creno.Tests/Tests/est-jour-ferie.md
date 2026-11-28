# Est jour férié

> C# : [EngineTests.cs:57](../EngineTests.cs#L57) <!-- mdat:EngineTests.cs#EngineTests.EstJourFerie -->

Report des jours fériés tombant une fin de semaine, vérifié contre la liste officielle des dates réelles de la convention collective du
personnel professionnel (Conseil du trésor, art. 4-4.01, 2023-2028) et la liste de fermeture 2026-2027 du ministère des Ressources naturelles
et des Forêts. Samedi : vendredi précédent ; dimanche : lundi suivant ; si la date est déjà fériée : l'autre côté de la fin de semaine,
puis le prochain jour ouvrable libre.

## Fête nationale 2023 : le samedi 24 juin n'est pas férié

``````yaml
jour: "2023-06-24"
expected:
  verify:
    - type: match
      data: "false"
``````

## … il est remis au vendredi 23 juin

``````yaml
jour: "2023-06-23"
expected:
  verify:
    - type: match
      data: "true"
``````

## Fête du Canada 2023 : le samedi 1er juillet n'est pas férié

``````yaml
jour: "2023-07-01"
expected:
  verify:
    - type: match
      data: "false"
``````

## … il est remis au vendredi 30 juin

``````yaml
jour: "2023-06-30"
expected:
  verify:
    - type: match
      data: "true"
``````

## Veille de Noël 2023 : le dimanche 24 décembre n'est pas férié (le lundi 25 est Noël)

``````yaml
jour: "2023-12-24"
expected:
  verify:
    - type: match
      data: "false"
``````

## … elle est remise au vendredi 22 décembre

``````yaml
jour: "2023-12-22"
expected:
  verify:
    - type: match
      data: "true"
``````

## Veille du jour de l'An 2023 : le dimanche 31 décembre n'est pas férié (le lundi 1er janvier est férié)

``````yaml
jour: "2023-12-31"
expected:
  verify:
    - type: match
      data: "false"
``````

## … elle est remise au vendredi 29 décembre

``````yaml
jour: "2023-12-29"
expected:
  verify:
    - type: match
      data: "true"
``````

## Lendemain de Noël 2026 : le samedi 26 décembre n'est pas férié (le vendredi 25 est Noël)

``````yaml
jour: "2026-12-26"
expected:
  verify:
    - type: match
      data: "false"
``````

## … il est remis au lundi 28 décembre

``````yaml
jour: "2026-12-28"
expected:
  verify:
    - type: match
      data: "true"
``````

## Lendemain du jour de l'An 2027 : le samedi 2 janvier n'est pas férié (le vendredi 1er est férié)

``````yaml
jour: "2027-01-02"
expected:
  verify:
    - type: match
      data: "false"
``````

## … il est remis au lundi 4 janvier

``````yaml
jour: "2027-01-04"
expected:
  verify:
    - type: match
      data: "true"
``````

## Noël 2027 : le samedi 25 décembre n'est pas férié (le vendredi 24 est la veille de Noël)

``````yaml
jour: "2027-12-25"
expected:
  verify:
    - type: match
      data: "false"
``````

## … il est remis au lundi 27 décembre

``````yaml
jour: "2027-12-27"
expected:
  verify:
    - type: match
      data: "true"
``````

## Lendemain de Noël 2027 : le dimanche 26 décembre n'est pas férié

``````yaml
jour: "2027-12-26"
expected:
  verify:
    - type: match
      data: "false"
``````

## … il est remis au mardi 28 décembre (le lundi 27 est déjà Noël)

``````yaml
jour: "2027-12-28"
expected:
  verify:
    - type: match
      data: "true"
``````

## Jour de l'An 2028 : le samedi 1er janvier n'est pas férié (le vendredi 31 décembre est férié)

``````yaml
jour: "2028-01-01"
expected:
  verify:
    - type: match
      data: "false"
``````

## … il est remis au lundi 3 janvier

``````yaml
jour: "2028-01-03"
expected:
  verify:
    - type: match
      data: "true"
``````

## Lendemain du jour de l'An 2028 : le dimanche 2 janvier n'est pas férié

``````yaml
jour: "2028-01-02"
expected:
  verify:
    - type: match
      data: "false"
``````

## … il est remis au mardi 4 janvier (le lundi 3 est déjà le jour de l'An)

``````yaml
jour: "2028-01-04"
expected:
  verify:
    - type: match
      data: "true"
``````

## Un jour ouvrable ordinaire entre Noël et le jour de l'An reste ouvert

``````yaml
jour: "2026-12-29"
expected:
  verify:
    - type: match
      data: "false"
``````
