<script setup lang="ts">
import type { BureauConfig } from '@creno/shared'
import { TOUS_LES_BUREAUX } from '../composables/useListePaginee'

/** Recherche par nom ou courriel + filtre de bureau, communs aux listes d'agents. */
const q = defineModel<string>('q', { required: true })
const bureau = defineModel<string>('bureau', { required: true })
defineProps<{ bureaux: BureauConfig[]; filtreActif: boolean }>()
const emit = defineEmits<{ filtrer: [immediat: boolean]; effacer: [] }>()
</script>

<template>
  <div class="creno-filtres">
    <utd-champ-form libelle="Rechercher un agent" precision="Nom ou courriel" format="lg">
      <input v-model="q" type="search" autocomplete="off" @input="emit('filtrer', false)" @keydown.enter.prevent="emit('filtrer', true)">
    </utd-champ-form>
    <utd-champ-form libelle="Bureau" format="md">
      <utd-liste-deroulante>
        <select v-model="bureau" @change="emit('filtrer', true)">
          <option :value="TOUS_LES_BUREAUX">Tous les bureaux</option>
          <option v-for="b in bureaux" :key="b.bureauId" :value="String(b.bureauId)">{{ b.nom }}</option>
        </select>
      </utd-liste-deroulante>
    </utd-champ-form>
    <button v-if="filtreActif" type="button" class="utd-btn tertiaire comme-lien compact" @click="emit('effacer')">Effacer les filtres</button>
  </div>
</template>
