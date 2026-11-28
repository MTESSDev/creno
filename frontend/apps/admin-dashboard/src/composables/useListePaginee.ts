import type { ListeParams, Page } from '@creno/shared'
import { computed, onBeforeUnmount, ref } from 'vue'
import { messageErreur } from '../notify'

/** Valeur du filtre « tous les bureaux » (une valeur vide s'afficherait comme l'invite « Effectuer un choix » dans UTD). */
export const TOUS_LES_BUREAUX = '*'

/**
 * État d'une liste volumineuse paginée côté serveur : recherche (avec délai), filtre de bureau, page, chargement.
 * Une réponse périmée (frappe plus rapide que le serveur) est ignorée.
 */
export function useListePaginee<T>(charger: (params: ListeParams) => Promise<Page<T>>, taillePage = 25) {
  const q = ref('')
  const bureau = ref(TOUS_LES_BUREAUX)
  const page = ref(1)
  const donnees = ref<Page<T> | null>(null)
  const chargement = ref(false)
  const erreur = ref<string | null>(null)

  let sequence = 0
  let minuterie: ReturnType<typeof setTimeout> | undefined

  const bureauId = computed(() => (bureau.value === TOUS_LES_BUREAUX ? undefined : Number(bureau.value)))
  const parametres = computed<ListeParams>(() => ({
    ...(q.value.trim() ? { q: q.value.trim() } : {}),
    ...(bureauId.value !== undefined ? { bureauId: bureauId.value } : {}),
    page: page.value,
    taillePage,
  }))
  const filtreActif = computed(() => q.value.trim() !== '' || bureau.value !== TOUS_LES_BUREAUX)

  async function recharger(): Promise<void> {
    const moi = ++sequence
    chargement.value = true
    erreur.value = null
    try {
      const reponse = await charger(parametres.value)
      if (moi !== sequence) return
      donnees.value = reponse
      page.value = reponse.numero // le serveur ramène à la dernière page existante si la liste a rétréci
    } catch (e) {
      if (moi === sequence) erreur.value = messageErreur(e)
    } finally {
      if (moi === sequence) chargement.value = false
    }
  }

  /** À appeler quand la recherche ou le bureau change : retour à la page 1 après un court délai de frappe. */
  function filtrer(immediat = false): void {
    clearTimeout(minuterie)
    minuterie = setTimeout(() => {
      page.value = 1
      void recharger()
    }, immediat ? 0 : 300)
  }

  function allerPage(numero: number): void {
    page.value = numero
    void recharger()
  }

  function effacerFiltres(): void {
    q.value = ''
    bureau.value = TOUS_LES_BUREAUX
    filtrer(true)
  }

  onBeforeUnmount(() => clearTimeout(minuterie))

  return { q, bureau, bureauId, page, donnees, chargement, erreur, filtreActif, recharger, filtrer, allerPage, effacerFiltres }
}
