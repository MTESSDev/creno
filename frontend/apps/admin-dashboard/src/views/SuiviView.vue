<script setup lang="ts">
import { dateIsoLocale, escapeHtml, formatDateHeure, formatDateLongue, formatPct, type ChargeBureau, type Dashboard, type EtatCharge, type RendezVousAdmin } from '@creno/shared'
import { computed, onMounted, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { avecTraitement, notifier, notifierErreur } from '../notify'
import { useEquipeStore } from '../stores/equipe'

const FUSEAU_PAR_DEFAUT = 'America/Toronto'

const equipe = useEquipeStore()
const route = useRoute()
// `?date=YYYY-MM-DD` permet de partager un lien vers un jour précis.
const dateDemandee = typeof route.query.date === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(route.query.date) ? route.query.date : null
const date = ref(dateDemandee ?? dateIsoLocale(new Date(), FUSEAU_PAR_DEFAUT))
const dashboard = ref<Dashboard | null>(null)
const erreur = ref<string | null>(null)
const chargement = ref(false)
/** Incrémentée à chaque chargement : recrée les composants UTD qui lisent leurs options à la création. */
const cle = ref(0)

const TOUS = '*'
const filtres = ref({ portee: 'jour', statut: TOUS, bureauId: TOUS, profilId: TOUS, texte: '' })

async function charger(): Promise<void> {
  chargement.value = true
  erreur.value = null
  try {
    dashboard.value = await equipe.apiEquipe().dashboard(date.value)
    cle.value++
  } catch (e) {
    erreur.value = e instanceof Error ? e.message : 'Erreur inattendue.'
  } finally {
    chargement.value = false
  }
}

onMounted(charger)
watch(date, () => {
  if (date.value) void charger()
})

const alertes = computed(() => (dashboard.value?.bureaux ?? []).filter((b) => b.actif && (b.etat === 'Atteint' || b.etat === 'Plein')))

const bureauxFiltre = computed(() => unique((dashboard.value?.rendezVous ?? []).map((r) => r.bureauAssigne)))
const profilsFiltre = computed(() => unique((dashboard.value?.rendezVous ?? []).map((r) => r.profil)))

function unique<T extends { id: number; nom: string }>(items: T[]): T[] {
  return [...new Map(items.map((i) => [i.id, i])).values()].sort((a, b) => a.nom.localeCompare(b.nom, 'fr'))
}

const rendezVousFiltres = computed(() => {
  const f = filtres.value
  const texte = f.texte.trim().toLowerCase()
  return (dashboard.value?.rendezVous ?? []).filter((r) => {
    if (f.portee === 'jour' && dateIsoLocale(new Date(r.debutUtc), r.fuseauHoraire) !== date.value) return false
    if (f.statut !== TOUS && r.statut !== f.statut) return false
    if (f.bureauId !== TOUS && r.bureauAssigne.id !== Number(f.bureauId)) return false
    if (f.profilId !== TOUS && r.profil.id !== Number(f.profilId)) return false
    if (texte && !`${r.clientNom} ${r.clientCourriel} ${r.clientReferenceExterne} ${r.agentNom}`.toLowerCase().includes(texte)) return false
    return true
  })
})

function effacerFiltres(): void {
  filtres.value = { portee: 'jour', statut: TOUS, bureauId: TOUS, profilId: TOUS, texte: '' }
}

const couleurEtat: Record<EtatCharge, string> = { Normal: 'vert', Approche: 'jaune', Atteint: 'rouge', Plein: 'rouge' }
const libelleEtat: Record<EtatCharge, string> = {
  Normal: 'Normal',
  Approche: 'Approche du seuil',
  Atteint: 'Seuil atteint : débordement actif',
  Plein: 'Plein',
}

function ariaJauge(b: ChargeBureau): string {
  return `Charge de ${formatPct(b.chargePct)} (${b.confirmes} sur ${b.capaciteMaxJour}). Seuil de débordement à ${b.seuilDebordementPct} %.`
}

const couleurStatut = { Confirme: 'vert', EnCours: 'jaune', Annule: 'rouge' } as const
const libelleStatut = { Confirme: 'Confirmé', EnCours: 'En cours', Annule: 'Annulé' } as const

async function annuler(evenement: Event, r: RendezVousAdmin): Promise<void> {
  const retour = await window.utd.message.afficher({
    type: 'avertissement',
    titre: 'Annuler ce rendez-vous ?',
    corps: `<p>Le rendez-vous de <strong>${escapeHtml(r.clientNom)}</strong> (${escapeHtml(formatDateHeure(r.debutUtc, r.fuseauHoraire))}) sera annulé et le créneau libéré dans le calendrier de l'agent.</p>`,
    texteBoutonPrimaire: 'Annuler le rendez-vous',
    texteBoutonSecondaire: 'Conserver',
  })
  if (retour !== 'primaire') return
  try {
    await avecTraitement(evenement, () => equipe.apiEquipe().annulerRendezVous(r.id))
    notifier('positif', 'Le rendez-vous a été annulé.', 'Rendez-vous annulé')
    await charger()
  } catch (e) {
    notifierErreur(e, "L'annulation a échoué")
  }
}
</script>

<template>
  <h1>Suivi des rendez-vous</h1>

  <div class="creno-barre-outils">
    <utd-champ-form libelle="Date" format="md">
      <input v-model="date" type="date">
    </utd-champ-form>
    <p v-if="dashboard">Semaine du {{ dashboard.semaineDu }} au {{ dashboard.semaineAu }}</p>
  </div>

  <utd-avis v-if="erreur" type="erreur" titre="Chargement impossible" tag-titre="h2"><p>{{ erreur }}</p></utd-avis>

  <template v-if="dashboard">
    <utd-avis v-if="alertes.length" :key="`alerte-${cle}`" type="avertissement" titre="Débordement actif" tag-titre="h2">
      <p v-for="b in alertes" :key="b.bureauId">
        {{ b.nom }} : {{ b.confirmes }} rendez-vous sur {{ b.capaciteMaxJour }} ({{ formatPct(b.chargePct) }}),
        le seuil de {{ b.seuilDebordementPct }} % est {{ b.etat === 'Plein' ? 'dépassé' : 'atteint' }} :
        les nouvelles demandes sont dirigées vers un bureau voisin.
      </p>
    </utd-avis>

    <h2>Charge par bureau — {{ formatDateLongue(`${dashboard.date}T12:00:00Z`, 'UTC') }}</h2>
    <p v-if="!dashboard.bureaux.length">Aucun bureau n'est configuré pour cette équipe. Configurez-les dans l'onglet « Bureaux ».</p>
    <utd-tuile-conteneur v-else :key="`tuiles-${cle}`">
      <utd-tuile-statique v-for="b in dashboard.bureaux" :key="b.bureauId" :titre="b.nom">
        <div slot="contenu">
          <p>
            <span class="creno-chiffre-cle">{{ b.confirmes }}</span> / {{ b.capaciteMaxJour }} rendez-vous
            <span class="utd-pastille creno-pastille-ligne" :class="b.actif ? couleurEtat[b.etat] : 'bleu'">{{ b.actif ? libelleEtat[b.etat] : 'Bureau inactif' }}</span>
          </p>
          <div class="creno-jauge" :class="b.etat.toLowerCase()" role="img" :aria-label="ariaJauge(b)">
            <span class="creno-jauge-remplissage" :style="{ width: Math.min(100, b.chargePct) + '%' }"></span>
            <span class="creno-jauge-seuil" :style="{ left: b.seuilDebordementPct + '%' }"></span>
          </div>
          <p>Charge : {{ formatPct(b.chargePct) }} · Seuil de débordement : {{ b.seuilDebordementPct }} %</p>
        </div>
      </utd-tuile-statique>
    </utd-tuile-conteneur>

    <h2 class="mt-32">Débordements du jour</h2>
    <p v-if="!dashboard.debordements.length">Aucun rendez-vous n'a débordé vers un autre bureau ce jour-là.</p>
    <table v-else class="utd-table rayee responsive">
      <caption class="utd-sr-only">Rendez-vous confirmés ayant débordé vers un autre bureau</caption>
      <thead>
        <tr><th>Bureau demandé</th><th>Bureau assigné</th><th class="utd-align-right">Rendez-vous</th></tr>
      </thead>
      <tbody>
        <tr v-for="d in dashboard.debordements" :key="`${d.bureauDemandeId}-${d.bureauAssigneId}`">
          <td>{{ d.bureauDemandeCode }}</td>
          <td>{{ d.bureauAssigneCode }}</td>
          <td class="utd-align-right">{{ d.nombre }}</td>
        </tr>
      </tbody>
    </table>

    <h2 class="mt-32">Rendez-vous</h2>
    <utd-section-filtres-recherche :key="`filtres-${cle}`" titre="Filtres" tag-titre="h3" reduit="false">
      <div class="utd-row-cols-1 utd-row-cols-md-3">
        <div class="utd-col">
          <utd-champ-form libelle="Période" format="md">
            <utd-liste-deroulante>
              <select v-model="filtres.portee">
                <option value="jour">Jour sélectionné</option>
                <option value="semaine">Semaine complète</option>
              </select>
            </utd-liste-deroulante>
          </utd-champ-form>
        </div>
        <div class="utd-col">
          <utd-champ-form libelle="Statut" format="md">
            <utd-liste-deroulante>
              <select v-model="filtres.statut">
                <option :value="TOUS">Tous</option>
                <option value="Confirme">Confirmé</option>
                <option value="EnCours">En cours</option>
                <option value="Annule">Annulé</option>
              </select>
            </utd-liste-deroulante>
          </utd-champ-form>
        </div>
        <div class="utd-col">
          <utd-champ-form libelle="Bureau assigné" format="md">
            <utd-liste-deroulante>
              <select v-model="filtres.bureauId">
                <option :value="TOUS">Tous</option>
                <option v-for="b in bureauxFiltre" :key="b.id" :value="String(b.id)">{{ b.nom }}</option>
              </select>
            </utd-liste-deroulante>
          </utd-champ-form>
        </div>
        <div class="utd-col">
          <utd-champ-form libelle="Profil" format="md">
            <utd-liste-deroulante>
              <select v-model="filtres.profilId">
                <option :value="TOUS">Tous</option>
                <option v-for="p in profilsFiltre" :key="p.id" :value="String(p.id)">{{ p.nom }}</option>
              </select>
            </utd-liste-deroulante>
          </utd-champ-form>
        </div>
        <div class="utd-col">
          <utd-champ-form libelle="Client ou agent" format="md" precision="Nom, courriel ou référence">
            <input v-model="filtres.texte" type="text" autocomplete="off">
          </utd-champ-form>
        </div>
      </div>
      <div slot="boutons">
        <button type="button" class="utd-btn compact tertiaire comme-lien" @click="effacerFiltres">Effacer les filtres</button>
      </div>
    </utd-section-filtres-recherche>

    <p class="mt-16" aria-live="polite">{{ rendezVousFiltres.length }} rendez-vous affiché(s).</p>
    <table v-if="rendezVousFiltres.length" class="utd-table rayee hover-lignes responsive">
      <caption class="utd-sr-only">Rendez-vous de l'équipe</caption>
      <thead>
        <tr>
          <th>Date et heure <small>(heure du bureau)</small></th><th>Profil</th><th>Mode</th><th>Bureau</th><th>Agent</th><th>Client</th><th>Statut</th>
          <th v-if="equipe.estGestionnaire"><span class="utd-sr-only">Actions</span></th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="r in rendezVousFiltres" :key="r.id">
          <td class="utd-no-wrap">{{ formatDateHeure(r.debutUtc, r.fuseauHoraire) }}</td>
          <td>{{ r.profil.nom }}</td>
          <td class="utd-no-wrap">{{ r.mode === 'enPersonne' ? 'En personne' : 'Virtuel (Teams)' }}</td>
          <td>
            {{ r.bureauAssigne.nom }}
            <span v-if="r.estDebordement" class="utd-pastille jaune creno-pastille-ligne">Débordement depuis {{ r.bureauDemande.code }}</span>
          </td>
          <td>{{ r.agentNom }}</td>
          <td>{{ r.clientNom }}<br><small>{{ r.clientCourriel }}</small></td>
          <td><span class="utd-pastille" :class="couleurStatut[r.statut]">{{ libelleStatut[r.statut] }}</span></td>
          <td v-if="equipe.estGestionnaire">
            <button v-if="r.statut !== 'Annule'" type="button" class="utd-btn tertiaire compact" @click="annuler($event, r)">Annuler</button>
          </td>
        </tr>
      </tbody>
    </table>
  </template>
</template>
