# Jours fériés

> C# : [EngineTests.cs:48](../EngineTests.cs#L48) <!-- mdat:EngineTests.cs#EngineTests.JoursFeries -->

Les 13 jours fériés et chômés de la fonction publique québécoise (Québec.ca) : 1er janvier, lendemain du jour de l'An, Vendredi saint,
lundi de Pâques, lundi qui précède le 25 mai, 24 juin, 1er juillet, 1er lundi de septembre, 2e lundi d'octobre,
veille de Noël, Noël, lendemain de Noël et veille du jour de l'An.

## 2026 (Pâques le 5 avril, le 25 mai est un lundi)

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
        - "2026-12-26 Lendemain de Noël"
        - "2026-12-31 Veille du jour de l'An"
``````

## 2027 (Pâques le 28 mars, le 25 mai est un mardi)

``````yaml
annee: 2027
expected:
  verify:
    - type: match
      data:
        - "2027-01-01 Jour de l'An"
        - "2027-01-02 Lendemain du jour de l'An"
        - "2027-03-26 Vendredi saint"
        - "2027-03-29 Lundi de Pâques"
        - "2027-05-24 Journée nationale des Patriotes"
        - "2027-06-24 Fête nationale du Québec"
        - "2027-07-01 Fête du Canada"
        - "2027-09-06 Fête du Travail"
        - "2027-10-11 Action de grâce"
        - "2027-12-24 Veille de Noël"
        - "2027-12-25 Noël"
        - "2027-12-26 Lendemain de Noël"
        - "2027-12-31 Veille du jour de l'An"
``````
