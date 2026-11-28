<script setup lang="ts">
import { onMounted, ref } from 'vue'

/**
 * Page hôte minimale. Elle ne connaît que son BFF (`/portal-bff/*`) : ni Creno.Api, ni clé API, ni secret.
 * La session ci-dessous est SIMULÉE (sélecteur de faux client) ; en réalité, c'est l'authentification du portail.
 */
interface ClientDemo { id: string; nom: string }
interface Evenement { heure: string; nom: string; detail: string }

const clients = ref<ClientDemo[]>([])
const clientChoisi = ref('')
const session = ref<ClientDemo | null>(null)
const evenements = ref<Evenement[]>([])
/** Bureau demandé : 001 est à Montréal (heure de l'Est), 215 aux Îles-de-la-Madeleine (heure de l'Atlantique). */
const bureauDemande = ref('001')
/** Service demandé : chaque profil offre un ou deux modes de rencontre (le widget propose le choix au client quand il y en a deux). */
const profils = [
  { code: 'OE', nom: 'Objectif emploi (virtuel ou en personne)' },
  { code: 'SUIVI_30', nom: 'Suivi de 30 minutes (virtuel seulement)' },
  { code: 'ORIENTATION', nom: 'Orientation professionnelle (en personne seulement)' },
]
const profilDemande = ref('OE')
/** Recrée le widget et le sélecteur à chaque changement de session. */
const cle = ref(0)

async function chargerSession(): Promise<void> {
  const r = await fetch('/portal-bff/session')
  const s = (await r.json()) as { authentifie: boolean; client: ClientDemo | null }
  session.value = s.authentifie ? s.client : null
  cle.value++
}

onMounted(async () => {
  clients.value = (await (await fetch('/portal-bff/demo/clients')).json()) as ClientDemo[]
  clientChoisi.value = clients.value[0]?.id ?? ''
  await chargerSession()
  // Démonstration : un client par défaut est connecté à l'ouverture de la page (une seule fois ; « Se déconnecter » reste possible).
  if (!session.value && clientChoisi.value) await seConnecter()
})

async function seConnecter(): Promise<void> {
  await fetch('/portal-bff/demo/login', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'creno-widget' },
    body: JSON.stringify({ clientId: clientChoisi.value }),
  })
  await chargerSession()
}

async function seDeconnecter(): Promise<void> {
  await fetch('/portal-bff/demo/logout', { method: 'POST', headers: { 'X-Requested-With': 'creno-widget' } })
  await chargerSession()
}

/** Le portail réagit aux CustomEvent natifs émis par le widget (ils remontent jusqu'ici). */
function surEvenementWidget(nom: string, e: Event): void {
  const detail = (e as CustomEvent).detail
  evenements.value.unshift({ heure: new Date().toLocaleTimeString('fr-CA'), nom, detail: JSON.stringify(detail, null, 2) })
  if (nom === 'creno-confirmed') {
    window.utd.notification.emettre({ type: 'positif', titre: 'Rendez-vous confirmé', message: 'Le portail a reçu la confirmation du widget.' })
  }
}
</script>

<template>
  <div class="utd-conteneur-principal">
    <header>
      <utd-piv-entete titre-site1="Mon dossier" titre-site2="Portail de démonstration" url-titre-site="/" url-logo="/"></utd-piv-entete>
    </header>

    <div class="utd-container">
      <main id="main">
        <h1>Mon dossier</h1>

        <utd-avis type="information" titre="Page de démonstration" tag-titre="h2">
          <p>
            Ce portail simule un site hôte. Le composant <code>&lt;creno-widget&gt;</code> ne contacte que ce portail
            (<code>/portal-bff/creno</code>) : la clé API et l'identité du client sont ajoutées côté serveur par le BFF.
          </p>
        </utd-avis>

        <h2 class="mt-32">Session simulée</h2>
        <p v-if="session">Connecté en tant que <strong>{{ session.nom }}</strong> ({{ session.id }}).</p>
        <p v-else>Aucun client connecté.</p>

        <div class="utd-row">
          <div class="utd-col-12 utd-col-md-6">
            <utd-champ-form v-if="clients.length" :key="`clients-${cle}`" libelle="Client connecté" format="lg">
              <utd-liste-deroulante largeur="lg">
                <select v-model="clientChoisi">
                  <option v-for="c in clients" :key="c.id" :value="c.id">{{ c.nom }} ({{ c.id }})</option>
                </select>
              </utd-liste-deroulante>
            </utd-champ-form>
          </div>
        </div>
        <div class="utd-zone-boutons">
          <button type="button" class="utd-btn primaire compact" @click="seConnecter">Se connecter</button>
          <button type="button" class="utd-btn secondaire compact" :disabled="!session" @click="seDeconnecter">Se déconnecter</button>
        </div>

        <h2 class="mt-32">Rendez-vous avec un conseiller</h2>
        <utd-champ-form libelle="Service demandé" format="lg">
          <utd-liste-deroulante largeur="lg">
            <select v-model="profilDemande">
              <option v-for="p in profils" :key="p.code" :value="p.code" :selected="profilDemande === p.code">{{ p.nom }}</option>
            </select>
          </utd-liste-deroulante>
        </utd-champ-form>
        <utd-champ-form libelle="Bureau le plus près de chez vous" format="lg">
          <utd-liste-deroulante largeur="lg">
            <select v-model="bureauDemande">
              <option value="001" :selected="bureauDemande === '001'">BSQ 001 — Montréal</option>
              <option value="215" :selected="bureauDemande === '215'">BSQ 215 — Îles-de-la-Madeleine</option>
            </select>
          </utd-liste-deroulante>
        </utd-champ-form>
        <div
          @creno-confirmed="surEvenementWidget('creno-confirmed', $event)"
          @creno-cancelled="surEvenementWidget('creno-cancelled', $event)"
          @creno-error="surEvenementWidget('creno-error', $event)"
        >
          <creno-widget
            :key="`widget-${cle}-${bureauDemande}-${profilDemande}`"
            proxy-base-url="/portal-bff/creno"
            equipe-code="EQUIPE_A"
            :profil-code="profilDemande"
            :bureau-code="bureauDemande"
            tag-titre="h3"
          ></creno-widget>
        </div>

        <utd-section class="mt-32" titre="Événements reçus du widget" tag-titre="h2" reduit="false">
          <p v-if="!evenements.length">Aucun événement pour l'instant.</p>
          <ul v-else>
            <li v-for="(e, i) in evenements" :key="i">
              <strong>{{ e.heure }} — {{ e.nom }}</strong>
              <pre>{{ e.detail }}</pre>
            </li>
          </ul>
        </utd-section>
      </main>
    </div>
  </div>

  <utd-hautpage></utd-hautpage>
  <footer class="utd">
    <utd-piv-pied-page annee-copyright="2026"></utd-piv-pied-page>
  </footer>
</template>
