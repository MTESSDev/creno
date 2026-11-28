# Rank agents

> C# : [EngineTests.cs:56](../EngineTests.cs#L56) <!-- mdat:EngineTests.cs#EngineTests.RankAgents -->

L'agent libre ayant le moins de rendez-vous confirmés sur la journée, puis la semaine, puis la priorité du profil, puis l'identifiant.

## Le moins chargé sur la journée d'abord

``````yaml
agents:
  - { Id: 1, Office: 1, Priorite: 10 }
  - { Id: 2, Office: 1, Priorite: 20 }
  - { Id: 3, Office: 1, Priorite: 5 }
workload:
  1: { Jour: 2, Semaine: 5 }
  2: { Jour: 0, Semaine: 9 }
  3: { Jour: 2, Semaine: 3 }
expected:
  verify:
    - type: match
      data: [2, 3, 1]
``````

## Égalité de charge : la priorité du profil départage

``````yaml
agents:
  - { Id: 1, Office: 1, Priorite: 30 }
  - { Id: 2, Office: 1, Priorite: 10 }
  - { Id: 3, Office: 1, Priorite: 20 }
workload: {}
expected:
  verify:
    - type: match
      data: [2, 3, 1]
``````

## Égalité complète : l'identifiant départage

``````yaml
agents:
  - { Id: 5, Office: 1, Priorite: 10 }
  - { Id: 4, Office: 1, Priorite: 10 }
workload: {}
expected:
  verify:
    - type: match
      data: [4, 5]
``````

## Égalité sur le jour et la semaine : la fenêtre glissante de 28 jours départage

L'équité se mesure dans la durée : l'agent qui a le moins de rendez-vous autour de la date passe en premier.

``````yaml
agents:
  - { Id: 1, Office: 1, Priorite: 10 }
  - { Id: 2, Office: 1, Priorite: 10 }
  - { Id: 3, Office: 1, Priorite: 10 }
workload:
  1: { Jour: 0, Semaine: 0, Fenetre: 5 }
  2: { Jour: 0, Semaine: 0, Fenetre: 2 }
  3: { Jour: 0, Semaine: 0, Fenetre: 9 }
expected:
  verify:
    - type: match
      data: [2, 1, 3]
``````

## Égalité complète : le moins récemment servi passe en premier (rotation)

L'agent 3 n'a jamais été servi, puis l'agent 2 (le plus ancien), puis l'agent 1 (le plus récent).

``````yaml
agents:
  - { Id: 1, Office: 1, Priorite: 10 }
  - { Id: 2, Office: 1, Priorite: 10 }
  - { Id: 3, Office: 1, Priorite: 10 }
workload:
  1: { Dernier: "2026-03-02T15:00:00Z" }
  2: { Dernier: "2026-03-01T10:00:00Z" }
expected:
  verify:
    - type: match
      data: [3, 2, 1]
``````

## La priorité du profil ne passe qu'après la rotation

L'agent 1 a la meilleure priorité mais a été servi plus récemment : l'agent 2 passe d'abord.

``````yaml
agents:
  - { Id: 1, Office: 1, Priorite: 1 }
  - { Id: 2, Office: 1, Priorite: 50 }
workload:
  1: { Dernier: "2026-03-02T15:00:00Z" }
  2: { Dernier: "2026-03-01T10:00:00Z" }
expected:
  verify:
    - type: match
      data: [2, 1]
``````

## Un agent nettement plus chargé le jour même passe après, quelle que soit sa rotation

``````yaml
agents:
  - { Id: 1, Office: 1, Priorite: 10 }
  - { Id: 2, Office: 1, Priorite: 10 }
workload:
  1: { Jour: 2, Dernier: "2026-01-01T10:00:00Z" }
  2: { Jour: 0, Dernier: "2026-03-02T15:00:00Z" }
expected:
  verify:
    - type: match
      data: [2, 1]
``````
