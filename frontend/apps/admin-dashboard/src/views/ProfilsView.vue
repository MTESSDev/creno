<script setup lang="ts">
import { ApiError, type ModeRencontre, type Profil } from '@creno/shared'
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { avecTraitement, notifier, notifierErreur } from '../notify'
import { useEquipeStore } from '../stores/equipe'

const equipe = useEquipeStore()
const profils = ref<Profil[]>([])
const erreur = ref<string | null>(null)
const cle = ref(0)

async function charger(): Promise<void> {
  erreur.value = null
  try {
    profils.value = await equipe.apiEquipe().profils()
    cle.value++
  } catch (e) {
    erreur.value = e instanceof Error ? e.message : 'Erreur inattendue.'
  }
}

onMounted(charger)

// ───────────── Création / modification d'un profil ─────────────

interface FormulaireProfil {
  id: number | null
  code: string
  nom: string
  dureeMinutes: number
  bufferAvantMinutes: number
  bufferApresMinutes: number
  actif: boolean
  virtuel: boolean
  enPersonne: boolean
}

const vide = (): FormulaireProfil => ({ id: null, code: '', nom: '', dureeMinutes: 30, bufferAvantMinutes: 0, bufferApresMinutes: 0, actif: true, virtuel: true, enPersonne: false })

const libelleModes = (modes: ModeRencontre[]): string =>
  modes.map((m) => (m === 'enPersonne' ? 'En personne' : 'Virtuel (Teams)')).join(' ou ')

const modesDuFormulaire = (f: FormulaireProfil): ModeRencontre[] => [...(f.virtuel ? ['virtuel' as const] : []), ...(f.enPersonne ? ['enPersonne' as const] : [])]
const formulaire = ref<FormulaireProfil>(vide())
const erreursChamps = ref<Record<string, string>>({})
const enCreation = computed(() => formulaire.value.id === null)

function nouveauProfil(): void {
  formulaire.value = vide()
  erreursChamps.value = {}
  window.utd.dialogue.afficher('dialogueProfil')
}

function modifierProfil(p: Profil): void {
  formulaire.value = { id: p.id, code: p.code, nom: p.nom, dureeMinutes: p.dureeMinutes, bufferAvantMinutes: p.bufferAvantMinutes, bufferApresMinutes: p.bufferApresMinutes, actif: p.actif, virtuel: p.modes.includes('virtuel'), enPersonne: p.modes.includes('enPersonne') }
  erreursChamps.value = {}
  window.utd.dialogue.afficher('dialogueProfil')
}

function valider(): boolean {
  const f = formulaire.value
  const e: Record<string, string> = {}
  if (enCreation.value && !/^[A-Z0-9_]{2,50}$/.test(f.code)) e.code = 'Lettres majuscules, chiffres et _ seulement (2 à 50 caractères).'
  if (!f.nom.trim()) e.nom = 'Le nom est obligatoire.'
  if (!Number.isInteger(f.dureeMinutes) || f.dureeMinutes < 5 || f.dureeMinutes > 480) e.dureeMinutes = 'La durée doit être entre 5 et 480 minutes.'
  if (!Number.isInteger(f.bufferAvantMinutes) || f.bufferAvantMinutes < 0 || f.bufferAvantMinutes > 120) e.bufferAvantMinutes = 'Entre 0 et 120 minutes.'
  if (!Number.isInteger(f.bufferApresMinutes) || f.bufferApresMinutes < 0 || f.bufferApresMinutes > 120) e.bufferApresMinutes = 'Entre 0 et 120 minutes.'
  if (!f.virtuel && !f.enPersonne) e.modes = 'Choisissez au moins un mode de rencontre.'
  erreursChamps.value = e
  return Object.keys(e).length === 0
}

async function enregistrerProfil(evenement: Event): Promise<void> {
  if (!valider()) return
  const f = formulaire.value
  try {
    await avecTraitement(evenement, async () => {
      const api = equipe.apiEquipe()
      if (f.id === null) await api.creerProfil({ code: f.code, nom: f.nom.trim(), dureeMinutes: f.dureeMinutes, bufferAvantMinutes: f.bufferAvantMinutes, bufferApresMinutes: f.bufferApresMinutes, actif: f.actif, modes: modesDuFormulaire(f) })
      else await api.modifierProfil(f.id, { nom: f.nom.trim(), dureeMinutes: f.dureeMinutes, bufferAvantMinutes: f.bufferAvantMinutes, bufferApresMinutes: f.bufferApresMinutes, actif: f.actif, modes: modesDuFormulaire(f) })
    })
    window.utd.dialogue.masquer('dialogueProfil')
    notifier('positif', enCreation.value ? 'Le profil a été créé.' : 'Le profil a été modifié.', 'Enregistré')
    await charger()
  } catch (e) {
    if (e instanceof ApiError && (e.status === 400 || e.status === 409)) {
      const champs: Record<string, string> = {}
      for (const [champ, cleChamp] of [['Code', 'code'], ['Nom', 'nom'], ['DureeMinutes', 'dureeMinutes'], ['BufferAvantMinutes', 'bufferAvantMinutes'], ['BufferApresMinutes', 'bufferApresMinutes'], ['Modes', 'modes']] as const) {
        const messages = e.fieldErrors(champ)
        if (messages.length) champs[cleChamp] = messages.join(' ')
      }
      if (e.status === 409) champs.code = e.problem.detail ?? 'Ce code existe déjà.'
      if (Object.keys(champs).length) { erreursChamps.value = champs; return }
    }
    notifierErreur(e, "L'enregistrement a échoué")
  }
}

function fermer(id: string): void {
  window.utd.dialogue.masquer(id)
}

</script>

<template>
  <h1>Profils de rendez-vous</h1>
  <p>Un profil définit la durée d'un rendez-vous, ses marges (buffers) et les agents qui peuvent l'offrir (liste paginée, avec recherche, dans « Gérer les agents »). Un agent peut appartenir à plusieurs profils, y compris d'autres équipes : son calendrier Outlook reste la seule source de vérité.</p>

  <utd-avis v-if="erreur" type="erreur" titre="Chargement impossible" tag-titre="h2"><p>{{ erreur }}</p></utd-avis>

  <div v-if="equipe.estGestionnaire" class="utd-zone-boutons">
    <button type="button" class="utd-btn primaire" @click="nouveauProfil">Nouveau profil</button>
  </div>

  <p v-if="!profils.length && !erreur">Cette équipe n'a pas encore de profil.</p>
  <table v-else-if="profils.length" class="utd-table rayee hover-lignes responsive">
    <caption class="utd-sr-only">Profils de l'équipe</caption>
    <thead>
      <tr>
        <th>Code</th><th>Nom</th><th class="utd-align-right">Durée</th><th class="utd-align-right">Marges (avant / après)</th><th>Modes de rencontre</th><th>État</th><th class="utd-align-right">Agents</th>
        <th><span class="utd-sr-only">Actions</span></th>
      </tr>
    </thead>
    <tbody>
      <tr v-for="p in profils" :key="p.id">
        <td><strong>{{ p.code }}</strong></td>
        <td>{{ p.nom }}</td>
        <td class="utd-align-right utd-no-wrap">{{ p.dureeMinutes }} min</td>
        <td class="utd-align-right utd-no-wrap">{{ p.bufferAvantMinutes }} / {{ p.bufferApresMinutes }} min</td>
        <td>{{ libelleModes(p.modes) }}</td>
        <td><span class="utd-pastille" :class="p.actif ? 'vert' : 'rouge'">{{ p.actif ? 'Actif' : 'Inactif' }}</span></td>
        <td class="utd-align-right">{{ p.nbAgents }}</td>
        <td class="utd-no-wrap">
          <button v-if="equipe.estGestionnaire" type="button" class="utd-btn tertiaire compact" @click="modifierProfil(p)">Modifier</button>
          <RouterLink class="utd-btn tertiaire compact" :to="`/profils/${p.id}/agents`">Gérer les agents<span class="utd-sr-only"> de {{ p.nom }}</span></RouterLink>
        </td>
      </tr>
    </tbody>
  </table>

  <!-- Création / modification -->
  <utd-dialog v-if="equipe.estGestionnaire" id="dialogueProfil" :titre="enCreation ? 'Nouveau profil' : 'Modifier le profil'" tag-titre="h2" id-focus-ouverture="champProfilNom">
    <p>* Champ obligatoire</p>
    <utd-champ-form v-if="enCreation" libelle="Code" format="md" obligatoire="true" precision="Identifiant stable utilisé par les portails (ex. OE). Non modifiable après la création." :invalide="String(!!erreursChamps.code)" :message-erreur="erreursChamps.code ?? ''">
      <input v-model="formulaire.code" type="text" autocomplete="off" @input="formulaire.code = formulaire.code.toUpperCase()">
    </utd-champ-form>
    <utd-champ-form libelle="Nom" format="xl" obligatoire="true" :invalide="String(!!erreursChamps.nom)" :message-erreur="erreursChamps.nom ?? ''">
      <input id="champProfilNom" v-model="formulaire.nom" type="text" autocomplete="off">
    </utd-champ-form>
    <div class="utd-row-cols-1 utd-row-cols-md-3">
      <div class="utd-col">
        <utd-champ-form libelle="Durée (minutes)" format="sm" obligatoire="true" :invalide="String(!!erreursChamps.dureeMinutes)" :message-erreur="erreursChamps.dureeMinutes ?? ''">
          <input v-model.number="formulaire.dureeMinutes" type="number" min="5" max="480" step="5">
        </utd-champ-form>
      </div>
      <div class="utd-col">
        <utd-champ-form libelle="Marge avant (min)" format="sm" :invalide="String(!!erreursChamps.bufferAvantMinutes)" :message-erreur="erreursChamps.bufferAvantMinutes ?? ''">
          <input v-model.number="formulaire.bufferAvantMinutes" type="number" min="0" max="120" step="5">
        </utd-champ-form>
      </div>
      <div class="utd-col">
        <utd-champ-form libelle="Marge après (min)" format="sm" :invalide="String(!!erreursChamps.bufferApresMinutes)" :message-erreur="erreursChamps.bufferApresMinutes ?? ''">
          <input v-model.number="formulaire.bufferApresMinutes" type="number" min="0" max="120" step="5">
        </utd-champ-form>
      </div>
    </div>
    <utd-champ-form libelle="Modes de rencontre offerts au client" obligatoire="true" precision="Cochez les deux pour laisser le client choisir. En personne : à l'adresse du bureau, sans débordement vers un autre bureau." :invalide="String(!!erreursChamps.modes)" :message-erreur="erreursChamps.modes ?? ''">
      <label>
        <input v-model="formulaire.virtuel" type="checkbox">
        <span>Virtuel (réunion Microsoft Teams)</span>
      </label>
      <label>
        <input v-model="formulaire.enPersonne" type="checkbox">
        <span>En personne</span>
      </label>
    </utd-champ-form>
    <utd-champ-form format="commutateur">
      <label>
        <input v-model="formulaire.actif" type="checkbox">
        <span>Profil actif (offert aux portails)</span>
      </label>
    </utd-champ-form>
    <div slot="pied">
      <button type="button" class="utd-btn secondaire compact" @click="fermer('dialogueProfil')">Annuler</button>
      <button type="button" class="utd-btn primaire compact" @click="enregistrerProfil">Enregistrer</button>
    </div>
  </utd-dialog>
</template>
