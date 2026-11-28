<script setup lang="ts">
import { dateIsoLocale, formatJourCivil, formatPct, libelleFuseau, type Statistiques } from '@creno/shared'
import { computed, onMounted, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { useEquipeStore } from '../stores/equipe'

const FUSEAU_PAR_DEFAUT = 'America/Toronto'

const equipe = useEquipeStore()
const route = useRoute()
const jourValide = (v: unknown): string | null => (typeof v === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(v) ? v : null)

function ajouterJours(jourIso: string, jours: number): string {
  const [y, m, d] = jourIso.split('-').map(Number)
  const date = new Date(Date.UTC(y ?? 1970, (m ?? 1) - 1, (d ?? 1) + jours))
  return date.toISOString().slice(0, 10)
}

// `?du=...&au=...` permet de partager un lien vers une période précise.
const au = ref(jourValide(route.query.au) ?? dateIsoLocale(new Date(), FUSEAU_PAR_DEFAUT))
const du = ref(jourValide(route.query.du) ?? ajouterJours(au.value, -29))
const stats = ref<Statistiques | null>(null)
const erreur = ref<string | null>(null)
const cle = ref(0)

async function charger(): Promise<void> {
  if (!du.value || !au.value) return
  erreur.value = null
  try {
    stats.value = await equipe.apiEquipe().statistiques(du.value, au.value)
    cle.value++
  } catch (e) {
    erreur.value = e instanceof Error ? e.message : 'Erreur inattendue.'
  }
}

onMounted(charger)
watch([du, au], () => void charger())

function plageRapide(jours: number): void {
  au.value = dateIsoLocale(new Date(), FUSEAU_PAR_DEFAUT)
  du.value = ajouterJours(au.value, -(jours - 1))
}

const maxBureau = computed(() => Math.max(1, ...(stats.value?.parBureau ?? []).map((b) => b.assignes)))
const maxProfil = computed(() => Math.max(1, ...(stats.value?.parProfil ?? []).map((p) => p.confirmes)))
const maxAgent = computed(() => Math.max(1, ...(stats.value?.parAgent ?? []).map((a) => a.confirmes)))
const maxJour = computed(() => Math.max(1, ...(stats.value?.parJour ?? []).map((j) => j.confirmes)))

const largeur = (valeur: number, max: number): string => `${Math.round((valeur / max) * 100)}%`
</script>

<template>
  <h1>Statistiques de répartition</h1>
  <p>Répartition des rendez-vous confirmés de l'équipe par bureau, profil, agent et jour. Les jours sont ceux de l'heure de {{ libelleFuseau(FUSEAU_PAR_DEFAUT) }}.</p>

  <div class="creno-barre-outils">
    <utd-champ-form libelle="Du" format="md"><input v-model="du" type="date" :max="au"></utd-champ-form>
    <utd-champ-form libelle="Au" format="md"><input v-model="au" type="date" :min="du"></utd-champ-form>
    <div class="utd-zone-boutons">
      <button type="button" class="utd-btn secondaire compact" @click="plageRapide(7)">7 derniers jours</button>
      <button type="button" class="utd-btn secondaire compact" @click="plageRapide(30)">30 derniers jours</button>
      <button type="button" class="utd-btn secondaire compact" @click="plageRapide(90)">90 derniers jours</button>
    </div>
  </div>

  <utd-avis v-if="erreur" type="erreur" titre="Chargement impossible" tag-titre="h2"><p>{{ erreur }}</p></utd-avis>

  <template v-if="stats">
    <utd-tuile-conteneur :key="`totaux-${cle}`">
      <utd-tuile-statique titre="Rendez-vous confirmés">
        <div slot="contenu"><p><span class="creno-chiffre-cle">{{ stats.totaux.confirmes }}</span></p></div>
      </utd-tuile-statique>
      <utd-tuile-statique titre="Annulés">
        <div slot="contenu"><p><span class="creno-chiffre-cle">{{ stats.totaux.annules }}</span></p></div>
      </utd-tuile-statique>
      <utd-tuile-statique titre="Débordements">
        <div slot="contenu"><p><span class="creno-chiffre-cle">{{ stats.totaux.debordements }}</span> ({{ formatPct(stats.totaux.tauxDebordementPct) }} des confirmés)</p></div>
      </utd-tuile-statique>
    </utd-tuile-conteneur>

    <p v-if="!stats.totaux.confirmes" class="mt-24">Aucun rendez-vous confirmé sur cette période.</p>

    <template v-else>
      <h2 class="mt-32">Par bureau</h2>
      <table class="utd-table rayee responsive">
        <caption class="utd-sr-only">Répartition des rendez-vous confirmés par bureau</caption>
        <thead>
          <tr>
            <th>Bureau</th><th>Rendez-vous traités</th><th class="utd-align-right">Part</th>
            <th class="utd-align-right">Demandés</th><th class="utd-align-right">Débordements reçus</th><th class="utd-align-right">Débordements envoyés</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="b in stats.parBureau" :key="b.bureauId">
            <td>{{ b.nom }}</td>
            <td>
              <div class="creno-barre" role="img" :aria-label="`${b.assignes} rendez-vous traités`"><span :style="{ width: largeur(b.assignes, maxBureau) }"></span></div>
              {{ b.assignes }}
            </td>
            <td class="utd-align-right">{{ formatPct(b.partAssignesPct) }}</td>
            <td class="utd-align-right">{{ b.demandes }}</td>
            <td class="utd-align-right">{{ b.debordementsRecus }}</td>
            <td class="utd-align-right">{{ b.debordementsEnvoyes }}</td>
          </tr>
        </tbody>
      </table>

      <h3 class="mt-24">Flux de débordement</h3>
      <p v-if="!stats.flux.length">Aucun débordement sur cette période.</p>
      <table v-else class="utd-table rayee responsive">
        <caption class="utd-sr-only">Rendez-vous ayant débordé, du bureau demandé vers le bureau assigné</caption>
        <thead><tr><th>Bureau demandé</th><th>Bureau assigné</th><th class="utd-align-right">Rendez-vous</th></tr></thead>
        <tbody>
          <tr v-for="f in stats.flux" :key="`${f.bureauDemandeId}-${f.bureauAssigneId}`">
            <td>{{ f.bureauDemandeCode }}</td><td>{{ f.bureauAssigneCode }}</td><td class="utd-align-right">{{ f.nombre }}</td>
          </tr>
        </tbody>
      </table>

      <h2 class="mt-32">Par profil</h2>
      <table class="utd-table rayee responsive">
        <caption class="utd-sr-only">Répartition des rendez-vous confirmés par profil</caption>
        <thead>
          <tr><th>Profil</th><th>Confirmés</th><th class="utd-align-right">Part</th><th class="utd-align-right">Annulés</th><th class="utd-align-right">Débordements</th></tr>
        </thead>
        <tbody>
          <tr v-for="p in stats.parProfil" :key="p.profilId">
            <td>{{ p.nom }} <small>({{ p.code }})</small></td>
            <td>
              <div class="creno-barre" role="img" :aria-label="`${p.confirmes} rendez-vous confirmés`"><span :style="{ width: largeur(p.confirmes, maxProfil) }"></span></div>
              {{ p.confirmes }}
            </td>
            <td class="utd-align-right">{{ formatPct(p.partPct) }}</td>
            <td class="utd-align-right">{{ p.annules }}</td>
            <td class="utd-align-right">{{ p.debordements }}</td>
          </tr>
        </tbody>
      </table>

      <h2 class="mt-32">Par agent</h2>
      <table class="utd-table rayee responsive">
        <caption class="utd-sr-only">Répartition des rendez-vous confirmés par agent</caption>
        <thead><tr><th>Agent</th><th>Bureau</th><th>Confirmés</th><th class="utd-align-right">Part</th></tr></thead>
        <tbody>
          <tr v-for="a in stats.parAgent" :key="a.agentId">
            <td>{{ a.nom }}</td>
            <td>{{ a.bureauCode }}</td>
            <td>
              <div class="creno-barre" role="img" :aria-label="`${a.confirmes} rendez-vous confirmés`"><span :style="{ width: largeur(a.confirmes, maxAgent) }"></span></div>
              {{ a.confirmes }}
            </td>
            <td class="utd-align-right">{{ formatPct(a.partPct) }}</td>
          </tr>
        </tbody>
      </table>

      <h2 class="mt-32">Par jour</h2>
      <table class="utd-table rayee responsive">
        <caption class="utd-sr-only">Rendez-vous confirmés par jour</caption>
        <thead><tr><th>Jour</th><th>Confirmés</th><th class="utd-align-right">Dont débordements</th></tr></thead>
        <tbody>
          <tr v-for="j in stats.parJour" :key="j.date">
            <td class="utd-no-wrap">{{ formatJourCivil(j.date) }}</td>
            <td>
              <div class="creno-barre" role="img" :aria-label="`${j.confirmes} rendez-vous confirmés`"><span :style="{ width: largeur(j.confirmes, maxJour) }"></span></div>
              {{ j.confirmes }}
            </td>
            <td class="utd-align-right">{{ j.debordements }}</td>
          </tr>
        </tbody>
      </table>
    </template>
  </template>
</template>
