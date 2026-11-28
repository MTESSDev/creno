# Seuil atteint

> C# : [EngineTests.cs:31](../EngineTests.cs#L31) <!-- mdat:EngineTests.cs#EngineTests.SeuilAtteint -->

ChargePct >= SeuilDebordementPct déclenche le débordement ; une capacité nulle est considérée pleine.

## 85 % pile atteint le seuil de 85 %

``````yaml
confirmes: 17
capacite: 20
seuil: 85
expected:
  verify:
    - type: match
      data: "true"
``````

## 80 % est sous le seuil

``````yaml
confirmes: 16
capacite: 20
seuil: 85
expected:
  verify:
    - type: match
      data: "false"
``````

## 87,5 % dépasse le seuil

``````yaml
confirmes: 7
capacite: 8
seuil: 85
expected:
  verify:
    - type: match
      data: "true"
``````

## 75 % est sous le seuil

``````yaml
confirmes: 6
capacite: 8
seuil: 85
expected:
  verify:
    - type: match
      data: "false"
``````

## Capacité nulle : bureau plein

``````yaml
confirmes: 0
capacite: 0
seuil: 85
expected:
  verify:
    - type: match
      data: "true"
``````

## Seuil de 100 % : atteint seulement à pleine capacité

``````yaml
confirmes: 99
capacite: 100
seuil: 100
expected:
  verify:
    - type: match
      data: "false"
``````
