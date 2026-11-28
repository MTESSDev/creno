import type { Equipe, EquipeApi } from '@creno/shared'
import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import { adminApi } from '../api'
import { messageErreur } from '../notify'

const CLE_EQUIPE = 'creno.equipeId'

/**
 * Équipe courante (cloisonnement par ligne d'affaires).
 * `api` est limité à l'équipe sélectionnée : `equipeId` est injecté dans tous les appels `/api/admin/equipes/{equipeId}/*`.
 */
export const useEquipeStore = defineStore('equipe', () => {
  const equipes = ref<Equipe[]>([])
  const equipeId = ref<number | null>(Number(localStorage.getItem(CLE_EQUIPE)) || null)
  const chargement = ref(false)
  const erreur = ref<string | null>(null)

  const equipe = computed(() => equipes.value.find((e) => e.id === equipeId.value) ?? null)
  const estGestionnaire = computed(() => equipe.value?.role === 'Gestionnaire')
  const api = computed<EquipeApi | null>(() => (equipeId.value === null ? null : adminApi.forEquipe(equipeId.value)))

  async function charger(): Promise<void> {
    chargement.value = true
    erreur.value = null
    try {
      equipes.value = await adminApi.equipes()
      // Équipe mémorisée devenue inaccessible (autre utilisateur, droits retirés) : on retombe sur la première.
      if (!equipes.value.some((e) => e.id === equipeId.value)) selectionner(equipes.value[0]?.id ?? null)
    } catch (e) {
      equipes.value = []
      selectionner(null)
      erreur.value = messageErreur(e)
    } finally {
      chargement.value = false
    }
  }

  function selectionner(id: number | null): void {
    equipeId.value = id
    if (id === null) localStorage.removeItem(CLE_EQUIPE)
    else localStorage.setItem(CLE_EQUIPE, String(id))
  }

  /** API de l'équipe courante ; les vues ne sont affichées que lorsqu'une équipe est sélectionnée. */
  function apiEquipe(): EquipeApi {
    if (!api.value) throw new Error('Aucune équipe sélectionnée.')
    return api.value
  }

  return { equipes, equipeId, equipe, estGestionnaire, api, chargement, erreur, charger, selectionner, apiEquipe }
})
