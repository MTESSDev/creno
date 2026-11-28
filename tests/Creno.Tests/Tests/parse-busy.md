# Parse busy

> C# : [EngineTests.cs:11](../EngineTests.cs#L11) <!-- mdat:EngineTests.cs#EngineTests.ParseBusy -->

Lecture de l'AvailabilityView Graph : tout caractère différent de `0` est occupé, les plages contiguës sont fusionnées.

## Deux blocs occupés séparés

``````yaml
view: "0022002200"
start: "2026-03-09T13:00:00Z"
interval: 15
expected:
  verify:
    - type: match
      data:
        - "13:30-14:00"
        - "14:30-15:00"
``````

## Provisoire, absent et travaille ailleurs bloquent aussi

``````yaml
view: "0134"
start: "2026-03-09T14:00:00Z"
interval: 30
expected:
  verify:
    - type: match
      data:
        - "14:30-16:00"
``````

## Occupé jusqu'à la fin de la plage

``````yaml
view: "002"
start: "2026-03-09T08:00:00Z"
interval: 60
expected:
  verify:
    - type: match
      data:
        - "10:00-11:00"
``````

## Entièrement libre

``````yaml
view: "0000"
start: "2026-03-09T08:00:00Z"
interval: 15
expected:
  verify:
    - type: match
      data: []
``````
