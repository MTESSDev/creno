/**
 * Logique de calendrier du widget (sans Vue, sans DOM) : grille d'un mois, navigation et instants de minuit au fuseau du bureau.
 * Les jours sont des chaînes `YYYY-MM-DD` ; les mois, `YYYY-MM`.
 */

export interface JourGrille {
  /** `YYYY-MM-DD` */
  jour: string
  numero: number
  /** Faux pour les jours du mois précédent ou suivant qui complètent les semaines. */
  dansLeMois: boolean
}

const pad = (n: number): string => String(n).padStart(2, '0')

export function jourIso(annee: number, mois: number, jour: number): string {
  return `${annee}-${pad(mois)}-${pad(jour)}`
}

function parseJour(jour: string): [number, number, number] {
  const [a, m, j] = jour.split('-').map(Number)
  return [a ?? 1970, m ?? 1, j ?? 1]
}

export function parseMois(cle: string): [number, number] {
  const [a, m] = cle.split('-').map(Number)
  return [a ?? 1970, m ?? 1]
}

export function moisDuJour(jour: string): string {
  return jour.slice(0, 7)
}

export function ajouterMois(cle: string, n: number): string {
  const [a, m] = parseMois(cle)
  const total = a * 12 + (m - 1) + n
  return `${Math.floor(total / 12)}-${pad((total % 12) + 1)}`
}

/** Compare deux clés de mois (`-1`, `0`, `1`). */
export function comparerMois(a: string, b: string): number {
  return a < b ? -1 : a > b ? 1 : 0
}

/**
 * Semaines complètes (dimanche -> samedi) couvrant le mois. Toujours 6 semaines si `toujoursSixSemaines`,
 * pour éviter que le widget change de hauteur d'un mois à l'autre.
 */
export function grilleMois(cle: string, toujoursSixSemaines = true): JourGrille[][] {
  const [annee, mois] = parseMois(cle)
  const premier = new Date(Date.UTC(annee, mois - 1, 1))
  const decalage = premier.getUTCDay() // dimanche = 0 : la semaine du calendrier commence le dimanche
  const debut = Date.UTC(annee, mois - 1, 1 - decalage)
  const joursDuMois = new Date(Date.UTC(annee, mois, 0)).getUTCDate()
  const nbSemaines = toujoursSixSemaines ? 6 : Math.ceil((decalage + joursDuMois) / 7)

  const semaines: JourGrille[][] = []
  for (let s = 0; s < nbSemaines; s++) {
    const semaine: JourGrille[] = []
    for (let j = 0; j < 7; j++) {
      const d = new Date(debut + (s * 7 + j) * 86400000)
      semaine.push({
        jour: jourIso(d.getUTCFullYear(), d.getUTCMonth() + 1, d.getUTCDate()),
        numero: d.getUTCDate(),
        dansLeMois: d.getUTCMonth() + 1 === mois && d.getUTCFullYear() === annee,
      })
    }
    semaines.push(semaine)
  }
  return semaines
}

/** Décalage UTC (en minutes, positif à l'est) d'un fuseau à un instant donné. */
function decalageMinutes(instant: Date, fuseau: string): number {
  const parties = new Intl.DateTimeFormat('en-US', {
    timeZone: fuseau, hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit',
  }).formatToParts(instant)
  const v = (type: string): number => Number(parties.find((p) => p.type === type)?.value ?? 0)
  const localEnUtc = Date.UTC(v('year'), v('month') - 1, v('day'), v('hour'), v('minute'), v('second'))
  return Math.round((localEnUtc - Math.floor(instant.getTime() / 1000) * 1000) / 60000)
}

/** Instant UTC correspondant à minuit (heure locale du fuseau) du jour donné ; tient compte des changements d'heure. */
export function minuitLocalUtc(jour: string, fuseau: string): Date {
  const [a, m, j] = parseJour(jour)
  const minuitEnUtc = Date.UTC(a, m - 1, j)
  // Deux passes : le décalage doit être celui de l'instant visé, pas celui de l'estimation initiale.
  let instant = minuitEnUtc - decalageMinutes(new Date(minuitEnUtc), fuseau) * 60000
  instant = minuitEnUtc - decalageMinutes(new Date(instant), fuseau) * 60000
  return new Date(instant)
}

/** Plage UTC [début, fin) d'un mois civil au fuseau donné (au plus 31 jours : accepté par l'API). */
export function plageDuMois(cle: string, fuseau: string): { debut: Date; fin: Date } {
  return {
    debut: minuitLocalUtc(`${cle}-01`, fuseau),
    fin: minuitLocalUtc(`${ajouterMois(cle, 1)}-01`, fuseau),
  }
}

/** Jour civil `YYYY-MM-DD` d'un instant, au fuseau donné. */
export function jourLocal(instant: Date, fuseau: string): string {
  const p = new Intl.DateTimeFormat('en-CA', { timeZone: fuseau, year: 'numeric', month: '2-digit', day: '2-digit' }).formatToParts(instant)
  const v = (type: string): string => p.find((x) => x.type === type)?.value ?? ''
  return `${v('year')}-${v('month')}-${v('day')}`
}

export function libelleMois(cle: string): string {
  const [a, m] = parseMois(cle)
  const texte = new Intl.DateTimeFormat('fr-CA', { timeZone: 'UTC', month: 'long', year: 'numeric' }).format(new Date(Date.UTC(a, m - 1, 1)))
  return texte.charAt(0).toUpperCase() + texte.slice(1)
}

export function libelleJourLong(jour: string): string {
  const [a, m, j] = parseJour(jour)
  const texte = new Intl.DateTimeFormat('fr-CA', { timeZone: 'UTC', weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' }).format(new Date(Date.UTC(a, m - 1, j)))
  return texte
}

export function libelleJourCourt(jour: string): string {
  const [a, m, j] = parseJour(jour)
  const texte = new Intl.DateTimeFormat('fr-CA', { timeZone: 'UTC', weekday: 'long', day: 'numeric', month: 'long' }).format(new Date(Date.UTC(a, m - 1, j)))
  return texte.charAt(0).toUpperCase() + texte.slice(1)
}

/** En-têtes des colonnes du calendrier, dans l'ordre de la grille : la semaine commence le dimanche. */
export const JOURS_SEMAINE: { court: string; long: string }[] = [
  { court: 'dim.', long: 'dimanche' }, { court: 'lun.', long: 'lundi' }, { court: 'mar.', long: 'mardi' },
  { court: 'mer.', long: 'mercredi' }, { court: 'jeu.', long: 'jeudi' }, { court: 'ven.', long: 'vendredi' }, { court: 'sam.', long: 'samedi' },
]
