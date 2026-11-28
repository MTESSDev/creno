/** Affichage : tout est stocké en UTC ; l'heure s'affiche au fuseau du bureau (ex. America/Toronto). */

const LOCALE = 'fr-CA'

export function formatHeure(iso: string, fuseauHoraire: string): string {
  return new Intl.DateTimeFormat(LOCALE, { timeZone: fuseauHoraire, hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(new Date(iso))
}

export function formatDateCourte(iso: string, fuseauHoraire: string): string {
  return new Intl.DateTimeFormat(LOCALE, { timeZone: fuseauHoraire, weekday: 'short', day: 'numeric', month: 'short' }).format(new Date(iso))
}

export function formatDateHeure(iso: string, fuseauHoraire: string): string {
  return `${formatDateCourte(iso, fuseauHoraire)} · ${formatHeure(iso, fuseauHoraire)}`
}

export function formatDateLongue(iso: string, fuseauHoraire: string): string {
  return new Intl.DateTimeFormat(LOCALE, { timeZone: fuseauHoraire, weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' }).format(new Date(iso))
}

/** `YYYY-MM-DD` d'un instant, au fuseau demandé (valeur d'un `<input type="date">`). */
export function dateIsoLocale(instant: Date, fuseauHoraire: string): string {
  const parts = new Intl.DateTimeFormat('en-CA', { timeZone: fuseauHoraire, year: 'numeric', month: '2-digit', day: '2-digit' }).formatToParts(instant)
  const get = (type: string) => parts.find((p) => p.type === type)?.value ?? ''
  return `${get('year')}-${get('month')}-${get('day')}`
}

/** Jour civil `YYYY-MM-DD` -> libellé (sans passer par un fuseau : la date est déjà « locale »). */
export function formatJourCivil(jour: string): string {
  const [y, m, d] = jour.split('-').map(Number)
  return new Intl.DateTimeFormat(LOCALE, { timeZone: 'UTC', weekday: 'short', day: 'numeric', month: 'short' }).format(new Date(Date.UTC(y ?? 1970, (m ?? 1) - 1, d ?? 1)))
}

export function formatPct(valeur: number): string {
  return `${new Intl.NumberFormat(LOCALE, { maximumFractionDigits: 1 }).format(valeur)} %`
}

export function escapeHtml(texte: string): string {
  return texte.replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c] ?? c)
}

/** Les bureaux sont à Montréal (heure de l'Est) ou aux Îles-de-la-Madeleine (heure de l'Atlantique). */
const NOMS_FUSEAUX: Record<string, string> = {
  'America/Toronto': "Montréal (heure de l'Est)",
  'America/Montreal': "Montréal (heure de l'Est)",
  'America/Halifax': "Îles-de-la-Madeleine (heure de l'Atlantique)",
}

export function libelleFuseau(fuseauHoraire: string): string {
  return NOMS_FUSEAUX[fuseauHoraire] ?? fuseauHoraire
}
