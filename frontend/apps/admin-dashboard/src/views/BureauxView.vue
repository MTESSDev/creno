<script setup lang="ts">
import { ApiError, libelleFuseau, type BureauConfig } from '@creno/shared'
import { computed, onMounted, reactive, ref } from 'vue'
import { avecTraitement, notifier, notifierErreur } from '../notify'
import { useEquipeStore } from '../stores/equipe'

const equipe = useEquipeStore()
const bureaux = ref<BureauConfig[]>([])
const erreur = ref<string | null>(null)
const cle = ref(0)

interface EtatBureau {
  capaciteMaxJour: number
  seuilDebordementPct: number
  actif: boolean
  /** Identifiants des bureaux cibles, du plus prioritaire au moins prioritaire. */
  cibles: number[]
  erreurs: Record<string, string>
}

const etats = reactive<Record<number, EtatBureau>>({})

async function charger(): Promise<void> {
  erreur.value = null
  try {
    bureaux.value = await equipe.apiEquipe().bureaux()
    for (const b of bureaux.value) {
      etats[b.bureauId] = {
        capaciteMaxJour: b.capaciteMaxJour ?? 8,
        seuilDebordementPct: b.seuilDebordementPct ?? 85,
        actif: b.actif ?? true,
        cibles: b.debordement.map((c) => c.bureauId),
        erreurs: {},
      }
    }
    cle.value++
  } catch (e) {
    erreur.value = e instanceof Error ? e.message : 'Erreur inattendue.'
  }
}

onMounted(charger)

const nomParId = computed(() => new Map(bureaux.value.map((b) => [b.bureauId, b])))

/** Bureaux pouvant être ajoutés comme cible : configurés pour l'équipe, différents de la source, pas déjà ciblés. */
function candidats(source: BureauConfig): BureauConfig[] {
  const etat = etats[source.bureauId]
  return bureaux.value.filter((b) => b.configure && b.bureauId !== source.bureauId && !etat?.cibles.includes(b.bureauId))
}

function ajouter(source: BureauConfig, cibleId: number): void {
  etats[source.bureauId]?.cibles.push(cibleId)
}

function retirer(source: BureauConfig, index: number): void {
  etats[source.bureauId]?.cibles.splice(index, 1)
}

function deplacer(source: BureauConfig, index: number, delta: -1 | 1): void {
  const cibles = etats[source.bureauId]?.cibles
  const cible = index + delta
  if (!cibles || cible < 0 || cible >= cibles.length) return
  const a = cibles[index]
  const b = cibles[cible]
  if (a === undefined || b === undefined) return
  cibles[index] = b
  cibles[cible] = a
}

function valider(etat: EtatBureau): boolean {
  const e: Record<string, string> = {}
  if (!Number.isInteger(etat.capaciteMaxJour) || etat.capaciteMaxJour < 1 || etat.capaciteMaxJour > 1000) e.capaciteMaxJour = 'La capacité doit être un entier entre 1 et 1000.'
  if (!Number.isInteger(etat.seuilDebordementPct) || etat.seuilDebordementPct < 1 || etat.seuilDebordementPct > 100) e.seuilDebordementPct = 'Le seuil doit être un entier entre 1 et 100.'
  etat.erreurs = e
  return Object.keys(e).length === 0
}

async function enregistrer(evenement: Event, b: BureauConfig): Promise<void> {
  const etat = etats[b.bureauId]
  if (!etat || !valider(etat)) return
  try {
    await avecTraitement(evenement, () =>
      equipe.apiEquipe().modifierBureauConfig(b.bureauId, {
        capaciteMaxJour: etat.capaciteMaxJour,
        seuilDebordementPct: etat.seuilDebordementPct,
        actif: etat.actif,
        debordement: [...etat.cibles],
      }))
    notifier('positif', `La configuration de ${b.nom} a été enregistrée.`, 'Enregistré')
    await charger()
  } catch (e) {
    if (e instanceof ApiError && e.status === 400) {
      etat.erreurs = {
        capaciteMaxJour: e.fieldErrors('CapaciteMaxJour').join(' '),
        seuilDebordementPct: e.fieldErrors('SeuilDebordementPct').join(' '),
      }
      return
    }
    notifierErreur(e, "L'enregistrement a échoué")
  }
}
</script>

<template>
  <h1>Bureaux : capacité et débordement</h1>
  <p>
    Chaque bureau a, pour cette équipe, une capacité maximale par jour et un seuil de débordement.
    Quand le seuil est atteint, ou qu'aucun agent n'est libre, les demandes sont dirigées vers le premier bureau de la liste de débordement qui est sous son seuil.
  </p>

  <utd-avis v-if="erreur" type="erreur" titre="Chargement impossible" tag-titre="h2"><p>{{ erreur }}</p></utd-avis>
  <utd-avis v-if="!equipe.estGestionnaire" type="information" titre="Lecture seule" tag-titre="h2">
    <p>Seuls les gestionnaires de l'équipe peuvent modifier la configuration des bureaux.</p>
  </utd-avis>

  <div :key="`bureaux-${cle}`">
    <utd-section v-for="b in bureaux" :key="b.bureauId" :titre="`${b.nom} (${b.code})`" tag-titre="h2" reduit="false" class="mt-16">
      <p>
        Heures d'ouverture : {{ b.heureOuverture }} – {{ b.heureFermeture }}, {{ libelleFuseau(b.fuseauHoraire) }}<template v-if="b.adresse"><br>Reçoit en personne : {{ b.adresse }}</template>
        <span class="utd-pastille creno-pastille-ligne" :class="b.configure ? 'vert' : 'jaune'">{{ b.configure ? 'Configuré' : 'Non configuré pour cette équipe' }}</span>
      </p>

      <template v-if="etats[b.bureauId]">
        <div class="utd-row-cols-1 utd-row-cols-md-3">
          <div class="utd-col">
            <utd-champ-form libelle="Capacité maximale par jour" format="sm" obligatoire="true" precision="Rendez-vous confirmés"
              :invalide="String(!!etats[b.bureauId]?.erreurs.capaciteMaxJour)" :message-erreur="etats[b.bureauId]?.erreurs.capaciteMaxJour ?? ''">
              <input v-model.number="etats[b.bureauId]!.capaciteMaxJour" type="number" min="1" max="1000" :disabled="!equipe.estGestionnaire">
            </utd-champ-form>
          </div>
          <div class="utd-col">
            <utd-champ-form libelle="Seuil de débordement (%)" format="sm" obligatoire="true" precision="Ex. 85"
              :invalide="String(!!etats[b.bureauId]?.erreurs.seuilDebordementPct)" :message-erreur="etats[b.bureauId]?.erreurs.seuilDebordementPct ?? ''">
              <input v-model.number="etats[b.bureauId]!.seuilDebordementPct" type="number" min="1" max="100" :disabled="!equipe.estGestionnaire">
            </utd-champ-form>
          </div>
          <div class="utd-col">
            <utd-champ-form format="commutateur">
              <label>
                <input v-model="etats[b.bureauId]!.actif" type="checkbox" :disabled="!equipe.estGestionnaire">
                <span>Bureau actif pour cette équipe</span>
              </label>
            </utd-champ-form>
          </div>
        </div>

        <h3>Ordre de débordement</h3>
        <p v-if="!etats[b.bureauId]?.cibles.length">Aucun bureau de débordement : les demandes ne quittent jamais ce bureau.</p>
        <ol v-else class="creno-liste-cibles">
          <li v-for="(cibleId, i) in etats[b.bureauId]?.cibles" :key="cibleId">
            <strong>{{ nomParId.get(cibleId)?.nom ?? cibleId }}</strong>
            <template v-if="equipe.estGestionnaire">
              <button type="button" class="utd-btn tertiaire compact" :disabled="i === 0" @click="deplacer(b, i, -1)">Monter<span class="utd-sr-only"> {{ nomParId.get(cibleId)?.nom }}</span></button>
              <button type="button" class="utd-btn tertiaire compact" :disabled="i === (etats[b.bureauId]?.cibles.length ?? 0) - 1" @click="deplacer(b, i, 1)">Descendre<span class="utd-sr-only"> {{ nomParId.get(cibleId)?.nom }}</span></button>
              <button type="button" class="utd-btn tertiaire compact" @click="retirer(b, i)">Retirer<span class="utd-sr-only"> {{ nomParId.get(cibleId)?.nom }}</span></button>
            </template>
          </li>
        </ol>
        <div v-if="equipe.estGestionnaire && candidats(b).length" class="utd-zone-boutons">
          <button v-for="c in candidats(b)" :key="c.bureauId" type="button" class="utd-btn secondaire compact" @click="ajouter(b, c.bureauId)">
            Ajouter {{ c.nom }}
          </button>
        </div>

        <div v-if="equipe.estGestionnaire" class="utd-zone-boutons mt-16">
          <button type="button" class="utd-btn primaire" @click="enregistrer($event, b)">Enregistrer {{ b.nom }}</button>
        </div>
      </template>
    </utd-section>
  </div>
</template>
