<script setup lang="ts">
import { ref, watch } from 'vue'

/**
 * Enveloppe de `utd-pagination` : le composant ne connaît pas le contenu, l'application charge la page demandée
 * (événement `changementPage`, émis sans `bubbles` : il faut l'écouter sur l'élément lui-même).
 */
defineProps<{ nbPages: number; page: number; libelle: string }>()
const emit = defineEmits<{ page: [numero: number] }>()

const element = ref<HTMLElement | null>(null)

function surChangementPage(e: Event): void {
  emit('page', (e as CustomEvent<{ page: number }>).detail.page)
}

// L'élément est recréé quand le nombre de pages change (clé ci-dessous) : l'écouteur suit l'élément courant.
watch(element, (nouveau, ancien) => {
  ancien?.removeEventListener('changementPage', surChangementPage)
  nouveau?.addEventListener('changementPage', surChangementPage)
}, { flush: 'post' })

</script>

<template>
  <utd-pagination
    v-if="nbPages > 1"
    ref="element"
    :key="nbPages"
    :nb-pages="String(nbPages)"
    :page-courante="String(page)"
    :libelle="libelle"
    format="court"
  ></utd-pagination>
</template>
