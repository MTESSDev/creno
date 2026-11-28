# Jours fériés

> C# : [EngineTests.cs:48](../EngineTests.cs#L48) <!-- mdat:EngineTests.cs#EngineTests.JoursFeries -->

Les 13 jours fériés et chômés de la fonction publique québécoise (Québec.ca), avec leur **date réelle** : un jour qui tombe un samedi est remis
au vendredi précédent, un dimanche au lundi suivant ; si cette date est déjà fériée (grappe Noël – jour de l'An), on essaie l'autre côté
de la fin de semaine, puis le prochain jour ouvrable libre.
Les dates attendues sont celles de la liste officielle de la convention collective du personnel professionnel (Conseil du trésor, art. 4-4.01).

## 2024 (aucun report : tous les jours tombent en semaine)

``````yaml
annee: 2024
expected:
  verify:
    - type: match
      data:
        - "2024-01-01 Jour de l'An"
        - "2024-01-02 Lendemain du jour de l'An"
        - "2024-03-29 Vendredi saint"
        - "2024-04-01 Lundi de Pâques"
        - "2024-05-20 Journée nationale des Patriotes"
        - "2024-06-24 Fête nationale du Québec"
        - "2024-07-01 Fête du Canada"
        - "2024-09-02 Fête du Travail"
        - "2024-10-14 Action de grâce"
        - "2024-12-24 Veille de Noël"
        - "2024-12-25 Noël"
        - "2024-12-26 Lendemain de Noël"
        - "2024-12-31 Veille du jour de l'An"
``````

## 2026 (le lendemain de Noël, un samedi, est remis au lundi 28 décembre)

``````yaml
annee: 2026
expected:
  verify:
    - type: match
      data:
        - "2026-01-01 Jour de l'An"
        - "2026-01-02 Lendemain du jour de l'An"
        - "2026-04-03 Vendredi saint"
        - "2026-04-06 Lundi de Pâques"
        - "2026-05-18 Journée nationale des Patriotes"
        - "2026-06-24 Fête nationale du Québec"
        - "2026-07-01 Fête du Canada"
        - "2026-09-07 Fête du Travail"
        - "2026-10-12 Action de grâce"
        - "2026-12-24 Veille de Noël"
        - "2026-12-25 Noël"
        - "2026-12-28 Lendemain de Noël"
        - "2026-12-31 Veille du jour de l'An"
``````

## 2027 (le 2 janvier, un samedi, est remis au lundi 4 ; Noël, un samedi, au lundi 27 ; le lendemain de Noël, un dimanche, au mardi 28)

``````yaml
annee: 2027
expected:
  verify:
    - type: match
      data:
        - "2027-01-01 Jour de l'An"
        - "2027-01-04 Lendemain du jour de l'An"
        - "2027-03-26 Vendredi saint"
        - "2027-03-29 Lundi de Pâques"
        - "2027-05-24 Journée nationale des Patriotes"
        - "2027-06-24 Fête nationale du Québec"
        - "2027-07-01 Fête du Canada"
        - "2027-09-06 Fête du Travail"
        - "2027-10-11 Action de grâce"
        - "2027-12-24 Veille de Noël"
        - "2027-12-27 Noël"
        - "2027-12-28 Lendemain de Noël"
        - "2027-12-31 Veille du jour de l'An"
``````
