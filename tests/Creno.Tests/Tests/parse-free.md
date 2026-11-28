# Parse free

> C# : [EngineTests.cs:21](../EngineTests.cs#L21) <!-- mdat:EngineTests.cs#EngineTests.ParseFree -->

Seul le caractère `0` est libre.

## Deux plages libres

``````yaml
view: "0120"
start: "2026-03-09T14:00:00Z"
interval: 30
expected:
  verify:
    - type: match
      data:
        - "14:00-14:30"
        - "15:30-16:00"
``````

## Travaille ailleurs (4) n'est pas libre

``````yaml
view: "0440"
start: "2026-03-09T09:00:00Z"
interval: 15
expected:
  verify:
    - type: match
      data:
        - "09:00-09:15"
        - "09:45-10:00"
``````
