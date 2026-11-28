// Tests du calendrier : `npm test -w @creno/widget` (node:test, sans dépendance).
import assert from 'node:assert/strict'
import { test } from 'node:test'
import { ajouterMois, grilleMois, JOURS_SEMAINE, jourLocal, minuitLocalUtc, plageDuMois } from './calendar.ts'

test('grilleMois : décembre 2026 commence un mardi, semaines dimanche -> samedi', () => {
  const g = grilleMois('2026-12')
  assert.equal(g.length, 6)
  assert.deepEqual(g[0]!.map((j) => j.jour), ['2026-11-29', '2026-11-30', '2026-12-01', '2026-12-02', '2026-12-03', '2026-12-04', '2026-12-05'])
  assert.equal(g[0]![0]!.dansLeMois, false)
  assert.equal(g[0]![1]!.dansLeMois, false)
  assert.equal(g[0]![2]!.dansLeMois, true)
  assert.equal(g.flat().filter((j) => j.dansLeMois).length, 31)
})

test('grilleMois : février 2026 commence un dimanche -> il ouvre directement la première semaine (4 semaines)', () => {
  const g = grilleMois('2026-02', false)
  assert.equal(g[0]![0]!.jour, '2026-02-01')
  assert.equal(g[0]![0]!.dansLeMois, true)
  assert.equal(g[0]![6]!.jour, '2026-02-07')
  assert.equal(g.length, 4)
})

test('grilleMois : chaque semaine commence un dimanche et finit un samedi', () => {
  for (const mois of ['2026-01', '2026-03', '2026-08', '2026-11', '2026-12']) {
    for (const semaine of grilleMois(mois)) {
      assert.equal(new Date(`${semaine[0]!.jour}T00:00:00Z`).getUTCDay(), 0, `${mois} : ${semaine[0]!.jour}`)
      assert.equal(new Date(`${semaine[6]!.jour}T00:00:00Z`).getUTCDay(), 6, `${mois} : ${semaine[6]!.jour}`)
    }
  }
})

test('JOURS_SEMAINE : la première colonne est le dimanche', () => {
  assert.equal(JOURS_SEMAINE[0]!.long, 'dimanche')
  assert.equal(JOURS_SEMAINE[6]!.long, 'samedi')
})

test('ajouterMois : passage d\'année dans les deux sens', () => {
  assert.equal(ajouterMois('2026-12', 1), '2027-01')
  assert.equal(ajouterMois('2027-01', -1), '2026-12')
  assert.equal(ajouterMois('2026-03', 12), '2027-03')
})

test('minuitLocalUtc : Toronto est à UTC-5 en hiver et UTC-4 en été', () => {
  assert.equal(minuitLocalUtc('2026-12-01', 'America/Toronto').toISOString(), '2026-12-01T05:00:00.000Z')
  assert.equal(minuitLocalUtc('2026-07-01', 'America/Toronto').toISOString(), '2026-07-01T04:00:00.000Z')
})

test('minuitLocalUtc : jour du changement d\'heure (minuit précède le saut de 2 h)', () => {
  assert.equal(minuitLocalUtc('2026-03-08', 'America/Toronto').toISOString(), '2026-03-08T05:00:00.000Z')
  assert.equal(minuitLocalUtc('2026-03-09', 'America/Toronto').toISOString(), '2026-03-09T04:00:00.000Z')
  assert.equal(minuitLocalUtc('2026-11-01', 'America/Toronto').toISOString(), '2026-11-01T04:00:00.000Z')
})

test('plageDuMois : au plus 31 jours, même quand le mois contient un changement d\'heure', () => {
  for (const mois of ['2026-01', '2026-03', '2026-10', '2026-11', '2026-12']) {
    const { debut, fin } = plageDuMois(mois, 'America/Toronto')
    const jours = (fin.getTime() - debut.getTime()) / 86400000
    assert.ok(jours <= 31.05 && jours >= 27.9, `${mois} : ${jours} jours`)
  }
  // novembre 2026 : 30 jours + 1 h gagnée au retour à l'heure normale
  const nov = plageDuMois('2026-11', 'America/Toronto')
  assert.equal((nov.fin.getTime() - nov.debut.getTime()) / 3600000, 30 * 24 + 1)
})

test('jourLocal : 03:00 UTC est encore la veille à Toronto', () => {
  assert.equal(jourLocal(new Date('2026-12-01T03:00:00Z'), 'America/Toronto'), '2026-11-30')
  assert.equal(jourLocal(new Date('2026-12-01T05:00:00Z'), 'America/Toronto'), '2026-12-01')
})
