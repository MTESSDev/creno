# Extraire courriels

> C# : [EngineTests.cs:57](../EngineTests.cs#L57) <!-- mdat:EngineTests.cs#EngineTests.ExtraireCourriels -->

Lecture d'une liste brute collée : séparateur « ; » ou fin de ligne, noms affichés ignorés (copie du champ « À » d'Outlook comprise),
courriels distincts sans égard à la casse. La virgule ne sépare pas deux entrées (elle sépare « nom, prénom »).

## Liste séparée par des points-virgules

``````yaml
liste: "alice.tremblay@creno.example;benoit.gagnon@creno.example; chantal.roy@creno.example"
expected:
  verify:
    - type: match
      data:
        Courriels:
          - alice.tremblay@creno.example
          - benoit.gagnon@creno.example
          - chantal.roy@creno.example
        Illisibles: []
``````

## Un courriel par ligne (Windows et Unix)

``````yaml
liste: "alice.tremblay@creno.example\r\nbenoit.gagnon@creno.example\ndavid.lavoie@creno.example\n"
expected:
  verify:
    - type: match
      data:
        Courriels:
          - alice.tremblay@creno.example
          - benoit.gagnon@creno.example
          - david.lavoie@creno.example
        Illisibles: []
``````

## Copie du champ « À » d'Outlook : « Nom, Prénom <courriel> »

La virgule du nom ne coupe pas l'entrée ; le nom affiché est ignoré.

``````yaml
liste: "Tremblay, Alice <alice.tremblay@creno.example>; Roy, Chantal <chantal.roy@creno.example>"
expected:
  verify:
    - type: match
      data:
        Courriels:
          - alice.tremblay@creno.example
          - chantal.roy@creno.example
        Illisibles: []
``````

## Doublons et casse : un seul courriel, en minuscules

``````yaml
liste: "Alice.Tremblay@Creno.Example; alice.tremblay@creno.example;ALICE.TREMBLAY@CRENO.EXAMPLE"
expected:
  verify:
    - type: match
      data:
        Courriels:
          - alice.tremblay@creno.example
        Illisibles: []
``````

## Morceaux sans courriel : signalés comme illisibles

``````yaml
liste: "alice.tremblay@creno.example; Benoît Gagnon; n'importe quoi ;;  ; chantal.roy@creno.example"
expected:
  verify:
    - type: match
      data:
        Courriels:
          - alice.tremblay@creno.example
          - chantal.roy@creno.example
        Illisibles:
          - Benoît Gagnon
          - n'importe quoi
``````

## Apostrophe et tiret dans l'adresse

``````yaml
liste: "marie-eve.o'brien@creno.example"
expected:
  verify:
    - type: match
      data:
        Courriels:
          - marie-eve.o'brien@creno.example
        Illisibles: []
``````

## Liste vide

``````yaml
liste: "   "
expected:
  verify:
    - type: match
      data:
        Courriels: []
        Illisibles: []
``````
