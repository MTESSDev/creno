import type { HeadersProvider } from '@creno/shared'
import { ref } from 'vue'

/**
 * Authentification du dashboard.
 * - Développement (`vite dev`, Creno.Api en `Auth:Mode=Dev`) : l'utilisateur est simulé par l'en-tête `X-Dev-User`.
 * - Production (`Auth:Mode=Entra`) : jeton Bearer Entra ID fourni par `setTokenProvider` (ex. MSAL), à brancher au démarrage.
 */
const CLE_UTILISATEUR_DEV = 'creno.devUser'

export const estModeDev = import.meta.env.DEV

export const utilisateurDev = ref(localStorage.getItem(CLE_UTILISATEUR_DEV) ?? 'gestionnaire.a@creno.example')

export function definirUtilisateurDev(upn: string): void {
  utilisateurDev.value = upn.trim()
  localStorage.setItem(CLE_UTILISATEUR_DEV, utilisateurDev.value)
}

let fournisseurJeton: (() => Promise<string>) | null = null

export function setTokenProvider(fournisseur: () => Promise<string>): void {
  fournisseurJeton = fournisseur
}

export const getAuthHeaders: HeadersProvider = async (): Promise<Record<string, string>> => {
  if (estModeDev) return { 'X-Dev-User': utilisateurDev.value }
  if (!fournisseurJeton) return {}
  return { Authorization: `Bearer ${await fournisseurJeton()}` }
}
