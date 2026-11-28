<script setup lang="ts">
import { computed } from 'vue'
import { grilleMois, JOURS_SEMAINE, libelleJourLong, libelleMois } from './calendar'

const props = defineProps<{
  mois: string
  /** Nombre de créneaux libres par jour (`YYYY-MM-DD`). Les jours absents sont indisponibles. */
  disponibilites: Record<string, number>
  jourChoisi: string
  aujourdhui: string
  peutReculer: boolean
  peutAvancer: boolean
  chargement: boolean
  idTitre: string
}>()

const emit = defineEmits<{ choisir: [jour: string]; precedent: []; suivant: [] }>()

const semaines = computed(() => grilleMois(props.mois))

function nombre(jour: string): number {
  return props.disponibilites[jour] ?? 0
}

function etiquette(jour: string): string {
  const n = nombre(jour)
  const base = libelleJourLong(jour)
  if (n === 0) return `${base}, aucun créneau`
  return `${base}, ${n} créneau${n > 1 ? 'x' : ''} disponible${n > 1 ? 's' : ''}`
}
</script>

<template>
  <div class="creno-calendrier" :aria-busy="chargement">
    <div class="creno-calendrier-entete">
      <button type="button" class="creno-nav" :disabled="!peutReculer" aria-label="Mois précédent" @click="emit('precedent')">
        <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true" focusable="false"><path d="M15 5l-7 7 7 7" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round" /></svg>
      </button>
      <h3 :id="idTitre" class="creno-mois" aria-live="polite">{{ libelleMois(mois) }}</h3>
      <button type="button" class="creno-nav" :disabled="!peutAvancer" aria-label="Mois suivant" @click="emit('suivant')">
        <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true" focusable="false"><path d="M9 5l7 7-7 7" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round" /></svg>
      </button>
    </div>

    <table class="creno-grille" role="grid" :aria-labelledby="idTitre">
      <thead>
        <tr>
          <th v-for="j in JOURS_SEMAINE" :key="j.long" scope="col"><abbr :title="j.long">{{ j.court }}</abbr></th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="(semaine, i) in semaines" :key="i">
          <td v-for="d in semaine" :key="d.jour" role="gridcell">
            <button
              v-if="d.dansLeMois"
              type="button"
              class="creno-jour"
              :class="{
                'est-dispo': nombre(d.jour) > 0,
                'est-choisi': d.jour === jourChoisi,
                'est-aujourdhui': d.jour === aujourdhui,
              }"
              :disabled="nombre(d.jour) === 0"
              :aria-label="etiquette(d.jour)"
              :aria-pressed="d.jour === jourChoisi"
              @click="emit('choisir', d.jour)"
            >{{ d.numero }}</button>
          </td>
        </tr>
      </tbody>
    </table>
  </div>
</template>
