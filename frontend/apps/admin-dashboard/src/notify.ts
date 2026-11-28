import { ApiError } from '@creno/shared'

/** Fonctions utilitaires autour de `window.utd` (notifications, traitement en cours). */

export function notifier(type: 'positif' | 'negatif' | 'neutre' | 'avertissement', message: string, titre?: string): void {
  window.utd.notification.emettre({ type, message, ...(titre ? { titre } : {}) })
}

export function messageErreur(e: unknown): string {
  if (e instanceof ApiError) return e.problem.detail ?? e.problem.title ?? `Erreur ${e.status}`
  return e instanceof Error ? e.message : 'Erreur inattendue.'
}

export function notifierErreur(e: unknown, titre = 'Une erreur est survenue'): void {
  notifier('negatif', messageErreur(e), titre)
}

/** Exécute `action` avec le spinner UTD sur le bouton qui a déclenché le clic. */
export async function avecTraitement<T>(evenement: Event, action: () => Promise<T>): Promise<T> {
  const bouton = evenement.currentTarget instanceof HTMLElement ? evenement.currentTarget : null
  if (bouton) window.utd.traitementEnCours.debuter(bouton)
  try {
    return await action()
  } finally {
    if (bouton) window.utd.traitementEnCours.terminer(bouton)
  }
}
