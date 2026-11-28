<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { RouterLink, RouterView, useRoute } from 'vue-router'
import { definirUtilisateurDev, estModeDev, utilisateurDev } from './auth'
import { useEquipeStore } from './stores/equipe'

const route = useRoute()
const equipeStore = useEquipeStore()

onMounted(() => equipeStore.charger())

// Le sélecteur est recréé quand la liste des équipes change : UTD lit les options du select à sa création.
const cleSelecteur = computed(() => equipeStore.equipes.map((e) => e.id).join('-'))
// Les vues sont recréées (donc rechargées) quand l'équipe ou l'utilisateur de développement change.
const cleVue = computed(() => `${equipeStore.equipeId}|${utilisateurDev.value}`)

const upnSaisi = ref(utilisateurDev.value)

function ouvrirDialogueUtilisateur(): void {
  upnSaisi.value = utilisateurDev.value
  window.utd.dialogue.afficher('dialogueUtilisateurDev')
}

function fermerDialogueUtilisateur(): void {
  window.utd.dialogue.masquer('dialogueUtilisateurDev')
}

async function changerUtilisateur(): Promise<void> {
  if (!upnSaisi.value.trim()) return
  definirUtilisateurDev(upnSaisi.value)
  window.utd.dialogue.masquer('dialogueUtilisateurDev')
  await equipeStore.charger()
}
</script>

<template>
  <div class="utd-conteneur-principal">
    <header>
      <utd-piv-entete titre-site1="Créno" titre-site2="Gestion des rendez-vous" url-titre-site="/suivi" url-logo="/suivi">
        <span slot="lienTitreSite"><RouterLink to="/suivi">Créno — Gestion des rendez-vous</RouterLink></span>
      </utd-piv-entete>
      <div class="utd-bandeau-principal">
        <div class="utd-container">
          <utd-menu-horizontal :path-courant="route.path" titre="Navigation du tableau de bord">
            <utd-menu-horizontal-item libelle="Suivi" href="/suivi"><RouterLink to="/suivi">Suivi</RouterLink></utd-menu-horizontal-item>
            <utd-menu-horizontal-item libelle="Profils" href="/profils"><RouterLink to="/profils">Profils</RouterLink></utd-menu-horizontal-item>
            <utd-menu-horizontal-item libelle="Bureaux" href="/bureaux"><RouterLink to="/bureaux">Bureaux</RouterLink></utd-menu-horizontal-item>
            <utd-menu-horizontal-item libelle="Statistiques" href="/statistiques"><RouterLink to="/statistiques">Statistiques</RouterLink></utd-menu-horizontal-item>
          </utd-menu-horizontal>
          <div v-if="estModeDev" class="utd-zone-raccourcis-connexion">
            <div class="utd-zone-connexion">
              <button type="button" class="utd-btn secondaire option-1 compact" @click="ouvrirDialogueUtilisateur">
                Utilisateur (dév.) : {{ utilisateurDev }}
              </button>
            </div>
          </div>
        </div>
      </div>
    </header>

    <div class="utd-container">
      <main id="main">
        <div class="creno-barre-outils">
          <utd-champ-form v-if="equipeStore.equipes.length" :key="cleSelecteur" libelle="Équipe" format="lg">
            <utd-liste-deroulante largeur="lg">
              <select :value="equipeStore.equipeId" @change="equipeStore.selectionner(Number(($event.target as HTMLSelectElement).value))">
                <option v-for="e in equipeStore.equipes" :key="e.id" :value="e.id" :selected="e.id === equipeStore.equipeId">
                  {{ e.nom }}
                </option>
              </select>
            </utd-liste-deroulante>
          </utd-champ-form>
          <p v-if="equipeStore.equipe">
            {{ equipeStore.equipe.ligneAffaires }} —
            <span class="utd-pastille" :class="equipeStore.estGestionnaire ? 'bleu' : 'jaune'">
              {{ equipeStore.estGestionnaire ? 'Gestionnaire' : 'Agent (lecture seule)' }}
            </span>
          </p>
        </div>

        <utd-avis v-if="equipeStore.erreur" type="erreur" titre="Accès impossible" tag-titre="h2">
          <p>{{ equipeStore.erreur }}</p>
        </utd-avis>
        <utd-avis v-else-if="!equipeStore.chargement && !equipeStore.equipes.length" type="information" titre="Aucune équipe" tag-titre="h2">
          <p>Vous n'êtes membre d'aucune équipe. Demandez à un gestionnaire de vous y ajouter.</p>
        </utd-avis>

        <RouterView v-if="equipeStore.equipeId !== null" :key="cleVue" />
      </main>
    </div>
  </div>

  <utd-hautpage></utd-hautpage>
  <footer class="utd">
    <utd-piv-pied-page annee-copyright="2026"></utd-piv-pied-page>
  </footer>

  <utd-dialog v-if="estModeDev" id="dialogueUtilisateurDev" titre="Utilisateur de développement" tag-titre="h2" id-focus-ouverture="champUtilisateurDev">
    <utd-champ-form libelle="Courriel (UPN)" format="xl" precision="Ex. : gestionnaire.a@creno.example, gestionnaire.b@creno.example, directeur@creno.example, alice.tremblay@creno.example (agent)">
      <input id="champUtilisateurDev" v-model="upnSaisi" type="email" autocomplete="off">
    </utd-champ-form>
    <div slot="pied">
      <button type="button" class="utd-btn secondaire compact" @click="fermerDialogueUtilisateur">Annuler</button>
      <button type="button" class="utd-btn primaire compact" @click="changerUtilisateur">Changer</button>
    </div>
  </utd-dialog>
</template>
