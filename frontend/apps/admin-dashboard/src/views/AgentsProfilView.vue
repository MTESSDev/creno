<script setup lang="ts">
import type { AgentAffecte, AgentDisponible, BureauConfig, Profil, RapportImport } from '@creno/shared'
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import FiltresAgents from '../components/FiltresAgents.vue'
import PaginationUtd from '../components/PaginationUtd.vue'
import { useListePaginee } from '../composables/useListePaginee'
import { avecTraitement, notifier, notifierErreur } from '../notify'
import { useEquipeStore } from '../stores/equipe'

/**
 * Affectation des agents d'un profil, conçue pour des centaines d'agents :
 * deux listes paginées côté serveur (affectés / disponibles), recherche, filtre de bureau, sélection et actions par lots.
 */
const route = useRoute()
const equipe = useEquipeStore()
const profilId = Number(route.params.profilId)

const profil = ref<Profil | null>(null)
const bureaux = ref<BureauConfig[]>([])
const erreur = ref<string | null>(null)
const prete = ref(false)

const affectes = useListePaginee<AgentAffecte>((p) => equipe.apiEquipe().agentsDuProfil(profilId, p))
const disponibles = useListePaginee<AgentDisponible>((p) => equipe.apiEquipe().agentsDisponibles(profilId, p))

const selectionAffectes = reactive(new Set<number>())
const selectionDisponibles = reactive(new Set<number>())
const prioriteAjout = ref(100)
const erreurPriorite = ref<string | null>(null)

async function chargerProfil(): Promise<void> {
  const profils = await equipe.apiEquipe().profils()
  profil.value = profils.find((p) => p.id === profilId) ?? null
}

async function charger(): Promise<void> {
  try {
    ;[bureaux.value] = await Promise.all([equipe.apiEquipe().bureaux(), chargerProfil()])
    if (!profil.value) {
      erreur.value = 'Profil introuvable pour cette équipe.'
      return
    }
    await Promise.all([affectes.recharger(), disponibles.recharger()])
  } catch (e) {
    erreur.value = e instanceof Error ? e.message : 'Erreur inattendue.'
  } finally {
    prete.value = true
  }
}

onMounted(charger)

/** Après toute modification : les deux listes et le total du profil changent. */
async function rechargerTout(): Promise<void> {
  selectionAffectes.clear()
  selectionDisponibles.clear()
  await Promise.all([chargerProfil(), affectes.recharger(), disponibles.recharger()])
}

// ───────────── Sélection ─────────────

function basculer(selection: Set<number>, id: number, coche: boolean): void {
  if (coche) selection.add(id)
  else selection.delete(id)
}

function toutPage(selection: Set<number>, ids: number[], coche: boolean): void {
  for (const id of ids) basculer(selection, id, coche)
}

const toutAffectesCoche = computed(() => {
  const items = affectes.donnees.value?.items ?? []
  return items.length > 0 && items.every((a) => selectionAffectes.has(a.agentId))
})
const toutDisponiblesCoche = computed(() => {
  const items = disponibles.donnees.value?.items ?? []
  return items.length > 0 && items.every((a) => selectionDisponibles.has(a.agentId))
})

function surFiltreAffectes(): void {
  selectionAffectes.clear()
}
function surFiltreDisponibles(): void {
  selectionDisponibles.clear()
}

// ───────────── Actions ─────────────

function prioriteValide(valeur: number): boolean {
  return Number.isInteger(valeur) && valeur >= 1 && valeur <= 1000
}

async function changerPriorite(agent: AgentAffecte, evenement: Event): Promise<void> {
  const champ = evenement.target as HTMLInputElement
  const valeur = Number(champ.value)
  if (valeur === agent.priorite) return
  if (!prioriteValide(valeur)) {
    erreurPriorite.value = `La priorité de ${agent.nomComplet} doit être un entier entre 1 et 1000.`
    champ.value = String(agent.priorite)
    return
  }
  erreurPriorite.value = null
  try {
    await equipe.apiEquipe().modifierPriorite(profilId, agent.agentId, valeur)
    agent.priorite = valeur
  } catch (e) {
    champ.value = String(agent.priorite)
    notifierErreur(e, 'La priorité n\'a pas été modifiée')
  }
}

async function retirer(ids: number[]): Promise<void> {
  if (!ids.length) return
  if (ids.length > 1) {
    const retour = await window.utd.message.afficher({
      type: 'avertissement',
      titre: `Retirer ${ids.length} agents du profil ?`,
      corps: '<p>Ils ne pourront plus être proposés pour ce profil. Les rendez-vous déjà pris ne sont pas touchés.</p>',
      texteBoutonPrimaire: 'Retirer',
      texteBoutonSecondaire: 'Annuler',
    })
    if (retour !== 'primaire') return
  }
  try {
    // Par tranches de 500 (limite de l'API) : la sélection peut couvrir plusieurs pages.
    let retires = 0
    for (let i = 0; i < ids.length; i += 500) retires += (await equipe.apiEquipe().retirerAgents(profilId, ids.slice(i, i + 500))).retires
    notifier('positif', `${retires} agent(s) retiré(s) du profil.`, 'Profil mis à jour')
    await rechargerTout()
  } catch (e) {
    notifierErreur(e, 'Le retrait a échoué')
  }
}

async function ajouterSelection(evenement: Event): Promise<void> {
  if (!prioriteValide(prioriteAjout.value)) {
    erreurPriorite.value = 'La priorité des agents ajoutés doit être un entier entre 1 et 1000.'
    return
  }
  erreurPriorite.value = null
  const ids = [...selectionDisponibles]
  try {
    let ajoutes = 0
    await avecTraitement(evenement, async () => {
      for (let i = 0; i < ids.length; i += 500) {
        const lot = ids.slice(i, i + 500).map((agentId) => ({ agentId, priorite: prioriteAjout.value }))
        ajoutes += (await equipe.apiEquipe().ajouterAgents(profilId, lot)).ajoutes
      }
    })
    notifier('positif', `${ajoutes} agent(s) ajouté(s) au profil.`, 'Profil mis à jour')
    await rechargerTout()
  } catch (e) {
    notifierErreur(e, "L'ajout a échoué")
  }
}

async function ajouterTousLesCorrespondants(evenement: Event): Promise<void> {
  const total = disponibles.donnees.value?.total ?? 0
  if (!total) return
  if (!prioriteValide(prioriteAjout.value)) {
    erreurPriorite.value = 'La priorité des agents ajoutés doit être un entier entre 1 et 1000.'
    return
  }
  erreurPriorite.value = null
  const retour = await window.utd.message.afficher({
    type: 'avertissement',
    titre: `Ajouter ${total} agent(s) au profil ?`,
    corps: `<p>Tous les agents correspondant à la recherche et au bureau choisis seront ajoutés avec la priorité ${prioriteAjout.value}.</p>`,
    texteBoutonPrimaire: `Ajouter ${total} agent(s)`,
    texteBoutonSecondaire: 'Annuler',
  })
  if (retour !== 'primaire') return
  try {
    const r = await avecTraitement(evenement, () => equipe.apiEquipe().ajouterAgentsParFiltre(profilId, {
      ...(disponibles.q.value.trim() ? { q: disponibles.q.value.trim() } : {}),
      ...(disponibles.bureauId.value !== undefined ? { bureauId: disponibles.bureauId.value } : {}),
      priorite: prioriteAjout.value,
    }))
    notifier('positif', `${r.ajoutes} agent(s) ajouté(s) au profil.`, 'Profil mis à jour')
    await rechargerTout()
  } catch (e) {
    notifierErreur(e, "L'ajout a échoué")
  }
}

// ───────────── Import d'une liste brute de courriels ─────────────

const listeImport = ref('')
const remplacerListe = ref(false)
const prioriteImport = ref(100)
const rapport = ref<RapportImport | null>(null)

// Toute modification de la saisie invalide l'analyse : on n'importe que ce qui vient d'être analysé.
watch([listeImport, remplacerListe, prioriteImport], () => { rapport.value = null })

const peutImporter = computed(() => !!rapport.value && (rapport.value.aAjouter > 0 || rapport.value.aRetirer > 0))

async function analyserListe(evenement: Event): Promise<void> {
  erreurPriorite.value = null
  if (!listeImport.value.trim()) {
    erreurPriorite.value = 'Collez au moins un courriel.'
    return
  }
  if (!prioriteValide(prioriteImport.value)) {
    erreurPriorite.value = 'La priorité des agents importés doit être un entier entre 1 et 1000.'
    return
  }
  try {
    rapport.value = await avecTraitement(evenement, () => equipe.apiEquipe().importerAgents(profilId, {
      liste: listeImport.value, priorite: prioriteImport.value, remplacer: remplacerListe.value, simuler: true,
    }))
  } catch (e) {
    rapport.value = null
    notifierErreur(e, "L'analyse a échoué")
  }
}

async function importerListe(evenement: Event): Promise<void> {
  const r = rapport.value
  if (!r || !peutImporter.value) return
  if (remplacerListe.value && r.aRetirer > 0) {
    const retour = await window.utd.message.afficher({
      type: 'avertissement',
      titre: `Remplacer la liste du profil ?`,
      corps: `<p>${r.aAjouter} agent(s) seront ajoutés et <strong>${r.aRetirer} agent(s) seront retirés</strong> du profil, car ils ne figurent pas dans la liste collée. Les rendez-vous déjà pris ne sont pas touchés.</p>`,
      texteBoutonPrimaire: 'Remplacer la liste',
      texteBoutonSecondaire: 'Annuler',
    })
    if (retour !== 'primaire') return
  }
  try {
    const fait = await avecTraitement(evenement, () => equipe.apiEquipe().importerAgents(profilId, {
      liste: listeImport.value, priorite: prioriteImport.value, remplacer: remplacerListe.value, simuler: false,
    }))
    notifier('positif', `${fait.aAjouter} agent(s) ajouté(s), ${fait.aRetirer} retiré(s).`, 'Liste importée')
    listeImport.value = ''
    rapport.value = null
    await rechargerTout()
  } catch (e) {
    notifierErreur(e, "L'import a échoué")
  }
}

function pageSur(donnees: { numero: number; nbPages: number; total: number } | null): string {
  return donnees ? `${donnees.total} agent(s) — page ${donnees.numero} sur ${donnees.nbPages}` : ''
}
</script>

<template>
  <p><RouterLink to="/profils">← Retour aux profils</RouterLink></p>
  <h1>Agents du profil<template v-if="profil"> « {{ profil.nom }} » <small>({{ profil.code }})</small></template></h1>

  <utd-avis v-if="erreur" type="erreur" titre="Chargement impossible" tag-titre="h2"><p>{{ erreur }}</p></utd-avis>
  <p v-else-if="!prete" role="status">Chargement…</p>

  <template v-if="profil">
    <p>
      Un agent peut appartenir à plusieurs profils, y compris d'autres équipes. À égalité de charge, la priorité la plus basse (1) est choisie en premier.
      <strong>{{ profil.nbAgents }}</strong> agent(s) affecté(s) à ce profil.
    </p>

    <utd-avis v-if="erreurPriorite" type="erreur" titre="Priorité invalide" tag-titre="h2" focus="true"><p>{{ erreurPriorite }}</p></utd-avis>

    <!-- ───── Importer une liste brute de courriels (gestionnaire) ───── -->
    <utd-section v-if="equipe.estGestionnaire" class="mt-24 mb-48" titre="Importer une liste d'agents" tag-titre="h2" reduit="true">
      <utd-champ-form
        libelle="Liste de courriels"
        precision="Collez des courriels séparés par des points-virgules, un par ligne, ou copiés du champ « À » d'Outlook. Seuls les courriels comptent : les noms affichés sont ignorés."
        format="xxl"
      >
        <textarea v-model="listeImport" rows="6" placeholder="alice.tremblay@creno.example; benoit.gagnon@creno.example; …"></textarea>
      </utd-champ-form>

      <utd-champ-form libelle="Mode d'import" format="compact">
        <label>
          <input v-model="remplacerListe" type="radio" name="mode-import" :value="false">
          <span>Ajouter à la liste existante (les agents déjà affectés sont conservés)</span>
        </label>
        <label>
          <input v-model="remplacerListe" type="radio" name="mode-import" :value="true">
          <span>Remplacer la liste existante (les agents absents de la liste collée sont retirés)</span>
        </label>
      </utd-champ-form>

      <utd-champ-form libelle="Priorité des agents ajoutés" format="sm">
        <input v-model.number="prioriteImport" type="number" min="1" max="1000">
      </utd-champ-form>

      <div class="utd-zone-boutons">
        <button type="button" class="utd-btn secondaire" @click="analyserListe">Analyser la liste</button>
        <button type="button" class="utd-btn primaire" :disabled="!peutImporter" @click="importerListe">Importer</button>
      </div>

      <utd-avis v-if="rapport" :key="`rapport-${rapport.courrielsLus}-${rapport.aAjouter}-${rapport.aRetirer}`" :type="rapport.nbInconnus || rapport.nbIllisibles ? 'avertissement' : 'information'" titre="Résultat de l'analyse" tag-titre="h3">
        <ul>
          <li><strong>{{ rapport.courrielsLus }}</strong> courriel(s) distinct(s) lu(s), dont <strong>{{ rapport.reconnus }}</strong> correspondent à un agent actif.</li>
          <li><strong>{{ rapport.aAjouter }}</strong> agent(s) seront ajoutés ; <strong>{{ rapport.dejaAffectes }}</strong> sont déjà affectés (conservés tels quels).</li>
          <li v-if="remplacerListe"><strong>{{ rapport.aRetirer }}</strong> agent(s) seront retirés (absents de la liste).</li>
          <li v-if="rapport.nbInconnus">
            <strong>{{ rapport.nbInconnus }}</strong> courriel(s) ne correspondent à aucun agent et seront ignorés :
            {{ rapport.inconnus.join(' ; ') }}<template v-if="rapport.nbInconnus > rapport.inconnus.length"> … et {{ rapport.nbInconnus - rapport.inconnus.length }} autre(s)</template>
          </li>
          <li v-if="rapport.nbInactifs">
            <strong>{{ rapport.nbInactifs }}</strong> agent(s) inactif(s) seront ignorés :
            {{ rapport.inactifs.join(' ; ') }}<template v-if="rapport.nbInactifs > rapport.inactifs.length"> … et {{ rapport.nbInactifs - rapport.inactifs.length }} autre(s)</template>
          </li>
          <li v-if="rapport.nbIllisibles">
            <strong>{{ rapport.nbIllisibles }}</strong> morceau(x) sans courriel seront ignorés :
            {{ rapport.illisibles.join(' ; ') }}<template v-if="rapport.nbIllisibles > rapport.illisibles.length"> … et {{ rapport.nbIllisibles - rapport.illisibles.length }} autre(s)</template>
          </li>
        </ul>
      </utd-avis>
    </utd-section>

    <!-- ───── Agents affectés ───── -->
    <h2>Agents affectés</h2>
    <FiltresAgents
      v-if="prete"
      v-model:q="affectes.q.value" v-model:bureau="affectes.bureau.value"
      :bureaux="bureaux" :filtre-actif="affectes.filtreActif.value"
      @filtrer="(i) => { surFiltreAffectes(); affectes.filtrer(i) }" @effacer="() => { surFiltreAffectes(); affectes.effacerFiltres() }"
    />
    <utd-avis v-if="affectes.erreur.value" type="erreur" titre="Chargement impossible" tag-titre="h3"><p>{{ affectes.erreur.value }}</p></utd-avis>

    <div v-if="equipe.estGestionnaire && selectionAffectes.size" class="utd-zone-boutons">
      <button type="button" class="utd-btn avertissement compact" @click="retirer([...selectionAffectes])">Retirer la sélection ({{ selectionAffectes.size }})</button>
    </div>

    <p class="mt-16" role="status" aria-live="polite">{{ pageSur(affectes.donnees.value) }}</p>
    <div :class="{ 'utd-fond-element-chargement': affectes.chargement.value }">
      <table v-if="affectes.donnees.value?.items.length" class="utd-table rayee hover-lignes compact responsive">
        <caption class="utd-sr-only">Agents affectés au profil</caption>
        <thead>
          <tr>
            <th v-if="equipe.estGestionnaire" class="utd-w-5">
              <utd-champ-form format="compact">
                <label><input type="checkbox" :checked="toutAffectesCoche" @change="toutPage(selectionAffectes, affectes.donnees.value!.items.map((a) => a.agentId), ($event.target as HTMLInputElement).checked)"><span class="utd-sr-only">Sélectionner tous les agents de la page</span></label>
              </utd-champ-form>
            </th>
            <th>Agent</th><th>Bureau</th><th class="utd-w-15">Priorité</th><th>État</th>
            <th v-if="equipe.estGestionnaire"><span class="utd-sr-only">Actions</span></th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="a in affectes.donnees.value.items" :key="a.agentId">
            <td v-if="equipe.estGestionnaire">
              <utd-champ-form format="compact">
                <label><input type="checkbox" :checked="selectionAffectes.has(a.agentId)" @change="basculer(selectionAffectes, a.agentId, ($event.target as HTMLInputElement).checked)"><span class="utd-sr-only">Sélectionner {{ a.nomComplet }}</span></label>
              </utd-champ-form>
            </td>
            <td>{{ a.nomComplet }}<br><small>{{ a.entraUserId }}</small></td>
            <td>{{ a.bureauCode }}</td>
            <td>
              <utd-champ-form v-if="equipe.estGestionnaire" class="creno-libelle-masque" :libelle="`Priorité de ${a.nomComplet}`" format="sm">
                <input type="number" min="1" max="1000" :value="a.priorite" @change="changerPriorite(a, $event)">
              </utd-champ-form>
              <template v-else>{{ a.priorite }}</template>
            </td>
            <td><span class="utd-pastille" :class="a.actif ? 'vert' : 'rouge'">{{ a.actif ? 'Actif' : 'Inactif' }}</span></td>
            <td v-if="equipe.estGestionnaire"><button type="button" class="utd-btn tertiaire compact" @click="retirer([a.agentId])">Retirer<span class="utd-sr-only"> {{ a.nomComplet }}</span></button></td>
          </tr>
        </tbody>
      </table>
      <p v-else-if="prete && !affectes.chargement.value">Aucun agent ne correspond.</p>
    </div>
    <PaginationUtd :nb-pages="affectes.donnees.value?.nbPages ?? 1" :page="affectes.page.value" libelle="Pagination des agents affectés" @page="affectes.allerPage" />

    <!-- ───── Ajouter des agents (gestionnaire) ───── -->
    <template v-if="equipe.estGestionnaire">
      <h2 class="mt-48">Ajouter des agents</h2>
      <p>Seuls les agents actifs qui ne sont pas déjà affectés à ce profil sont listés.</p>
      <FiltresAgents
        v-if="prete"
        v-model:q="disponibles.q.value" v-model:bureau="disponibles.bureau.value"
        :bureaux="bureaux" :filtre-actif="disponibles.filtreActif.value"
        @filtrer="(i) => { surFiltreDisponibles(); disponibles.filtrer(i) }" @effacer="() => { surFiltreDisponibles(); disponibles.effacerFiltres() }"
      />
      <utd-avis v-if="disponibles.erreur.value" type="erreur" titre="Chargement impossible" tag-titre="h3"><p>{{ disponibles.erreur.value }}</p></utd-avis>

      <div class="creno-barre-outils">
        <utd-champ-form libelle="Priorité des agents ajoutés" format="sm">
          <input v-model.number="prioriteAjout" type="number" min="1" max="1000">
        </utd-champ-form>
        <div class="utd-zone-boutons">
          <button type="button" class="utd-btn primaire compact" :disabled="!selectionDisponibles.size" @click="ajouterSelection">Ajouter la sélection ({{ selectionDisponibles.size }})</button>
          <button type="button" class="utd-btn secondaire compact" :disabled="!(disponibles.donnees.value?.total)" @click="ajouterTousLesCorrespondants">
            Ajouter les {{ disponibles.donnees.value?.total ?? 0 }} agents correspondants
          </button>
        </div>
      </div>

      <p role="status" aria-live="polite">{{ pageSur(disponibles.donnees.value) }}</p>
      <div :class="{ 'utd-fond-element-chargement': disponibles.chargement.value }">
        <table v-if="disponibles.donnees.value?.items.length" class="utd-table rayee hover-lignes compact responsive">
          <caption class="utd-sr-only">Agents pouvant être ajoutés au profil</caption>
          <thead>
            <tr>
              <th class="utd-w-5">
                <utd-champ-form format="compact">
                  <label><input type="checkbox" :checked="toutDisponiblesCoche" @change="toutPage(selectionDisponibles, disponibles.donnees.value!.items.map((a) => a.agentId), ($event.target as HTMLInputElement).checked)"><span class="utd-sr-only">Sélectionner tous les agents de la page</span></label>
                </utd-champ-form>
              </th>
              <th>Agent</th><th>Bureau</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="a in disponibles.donnees.value.items" :key="a.agentId">
              <td>
                <utd-champ-form format="compact">
                  <label><input type="checkbox" :checked="selectionDisponibles.has(a.agentId)" @change="basculer(selectionDisponibles, a.agentId, ($event.target as HTMLInputElement).checked)"><span class="utd-sr-only">Sélectionner {{ a.nomComplet }}</span></label>
                </utd-champ-form>
              </td>
              <td>{{ a.nomComplet }}<br><small>{{ a.entraUserId }}</small></td>
              <td>{{ a.bureauCode }}</td>
            </tr>
          </tbody>
        </table>
        <p v-else-if="prete && !disponibles.chargement.value">Aucun agent disponible ne correspond.</p>
      </div>
      <PaginationUtd :nb-pages="disponibles.donnees.value?.nbPages ?? 1" :page="disponibles.page.value" libelle="Pagination des agents disponibles" @page="disponibles.allerPage" />
    </template>
  </template>
</template>
