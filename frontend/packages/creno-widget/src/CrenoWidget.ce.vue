<script setup lang="ts">
import {
  ApiError, createBookingApi, createHttpClient, libelleFuseau,
  type Creneau, type ModeRencontre, type ReservationResponse,
} from '@creno/shared'
import { computed, onMounted, ref, useHost, watch } from 'vue'
import { ajouterMois, comparerMois, jourLocal, libelleJourCourt, libelleJourLong, moisDuJour, plageDuMois } from './calendar'
import MonthCalendar from './MonthCalendar.vue'

const props = withDefaults(defineProps<{
  /** Préfixe du BFF du portail hôte (ex. `/portal-bff/creno`). Le widget ne parle jamais directement à Creno.Api. */
  proxyBaseUrl: string
  equipeCode: string
  profilCode: string
  bureauCode: string
  /** Titre affiché dans le volet d'information. */
  titre?: string
  /** Texte libre sous le titre (ex. nom du service). */
  description?: string
  /** Nombre de mois proposés, à partir du mois courant. */
  moisHorizon?: number
  /** Fuseau de départ, avant la première réponse : ensuite, le fuseau du bureau demandé (Montréal ou Îles-de-la-Madeleine) fait foi. */
  fuseauHoraire?: string
  /** Balise du titre (h1 à h6), à choisir selon la hiérarchie de titres de la page hôte. */
  tagTitre?: string
  /** Mode de rencontre proposé au départ (`virtuel` ou `enPersonne`) ; absent : celui par défaut du profil. Le client peut en changer si le profil offre les deux. */
  mode?: ModeRencontre
}>(), { titre: 'Prendre rendez-vous', description: '', moisHorizon: 3, fuseauHoraire: 'America/Toronto', tagTitre: 'h2' })

type Etape = 'choix' | 'confirmation' | 'confirme' | 'annule'

const LIBELLE_VIRTUEL = 'Rencontre virtuelle (Microsoft Teams)'

const host = useHost()
const instance = Math.random().toString(36).slice(2, 8)

const etape = ref<Etape>('choix')
const chargementInitial = ref(true)
const chargementMois = ref(false)
const nonConnecte = ref(false)
const erreur = ref<{ titre: string; detail: string } | null>(null)

/** Fuseau d'affichage = celui du bureau demandé (renvoyé par l'API) ; toutes les heures du widget sont exprimées dans ce fuseau. */
const fuseauAffiche = ref(props.fuseauHoraire)

const aujourdhui = computed(() => jourLocal(new Date(), fuseauAffiche.value))
const moisCourant = computed(() => moisDuJour(aujourdhui.value))
const dernierMois = computed(() => ajouterMois(moisCourant.value, Math.max(1, props.moisHorizon) - 1))

const moisAffiche = ref('')
const parJour = ref<Record<string, Creneau[]>>({})
const moisCharges = ref<string[]>([])
const dureeMinutes = ref<number | null>(null)
const bureauDemandeCode = ref(props.bureauCode)
const jourChoisi = ref('')
const creneauChoisi = ref<Creneau | null>(null)
const reservation = ref<ReservationResponse | null>(null)

/** Mode choisi : virtuel (lien Teams) ou en personne (adresse du bureau). Le client choisit si le profil offre les deux. */
const modeChoisi = ref<ModeRencontre | null>(props.mode ?? null)
const modesPermis = ref<ModeRencontre[]>([])
const adresseBureau = ref<string | null>(null)
const nomBureauDemande = ref('')
const enPersonne = computed(() => modeChoisi.value === 'enPersonne')

const api = computed(() => createBookingApi(createHttpClient({
  baseUrl: props.proxyBaseUrl,
  // Le BFF exige cet en-tête sur les écritures (défense en profondeur avec le cookie SameSite=Strict).
  getHeaders: () => ({ 'X-Requested-With': 'creno-widget' }),
})))

// ───────────── Événements natifs pour le portail hôte ─────────────

function emettre(nom: 'creno-confirmed' | 'creno-cancelled' | 'creno-error', detail: unknown): void {
  host?.dispatchEvent(new CustomEvent(nom, { detail, bubbles: true, composed: true }))
}

function signaler(phase: 'disponibilites' | 'reservation' | 'annulation', e: unknown): { titre: string; detail: string } {
  const status = e instanceof ApiError ? e.status : 0
  const titre = e instanceof ApiError ? (e.problem.title ?? 'Erreur') : 'Service injoignable'
  const detail = e instanceof ApiError
    ? (e.problem.detail ?? e.message)
    : 'Impossible de joindre le service de réservation. Vérifiez votre connexion et réessayez.'
  emettre('creno-error', { phase, status, titre, detail })
  return { titre, detail }
}

// ───────────── Disponibilités : un mois à la fois (l'API accepte au plus 31 jours) ─────────────

async function chargerMois(cle: string): Promise<void> {
  if (moisCharges.value.includes(cle)) return
  const { debut, fin } = plageDuMois(cle, fuseauAffiche.value)
  const maintenant = new Date()
  const depart = debut > maintenant ? debut : maintenant

  if (depart < fin) {
    const reponse = await api.value.disponibilites({
      equipeCode: props.equipeCode, profilCode: props.profilCode, bureauCode: props.bureauCode,
      debut: depart.toISOString(), fin: fin.toISOString(), mode: modeChoisi.value ?? undefined,
    })
    dureeMinutes.value = reponse.dureeMinutes
    modeChoisi.value = reponse.mode
    modesPermis.value = reponse.modesPermis
    adresseBureau.value = reponse.bureauDemande.adresse ?? null
    nomBureauDemande.value = reponse.bureauDemande.nom
    bureauDemandeCode.value = reponse.bureauDemandeCode
    fuseauAffiche.value = reponse.bureauDemande.fuseauHoraire
    const ajout: Record<string, Creneau[]> = {}
    for (const c of reponse.creneaux) {
      // Le jour du calendrier est le jour local du bureau DEMANDÉ, même pour un créneau en débordement dans un autre fuseau.
      const jour = jourLocal(new Date(c.debutUtc), fuseauAffiche.value)
      ;(ajout[jour] ??= []).push(c)
    }
    parJour.value = { ...parJour.value, ...ajout }
  }
  moisCharges.value = [...moisCharges.value, cle]
}

function premierJourDispo(cle: string): string | null {
  return Object.keys(parJour.value).filter((j) => moisDuJour(j) === cle).sort()[0] ?? null
}

/** Charge le mois courant ; s'il est vide, avance jusqu'au premier mois qui a des créneaux et sélectionne son premier jour. */
async function initialiser(): Promise<void> {
  chargementInitial.value = true
  erreur.value = null
  nonConnecte.value = false
  fuseauAffiche.value = props.fuseauHoraire
  etape.value = 'choix'
  reservation.value = null
  creneauChoisi.value = null
  jourChoisi.value = ''
  parJour.value = {}
  moisCharges.value = []
  moisAffiche.value = moisCourant.value
  try {
    let cle = moisCourant.value
    for (;;) {
      await chargerMois(cle)
      const premier = premierJourDispo(cle)
      if (premier) {
        moisAffiche.value = cle
        jourChoisi.value = premier
        break
      }
      if (comparerMois(cle, dernierMois.value) >= 0) break
      cle = ajouterMois(cle, 1)
    }
  } catch (e) {
    if (e instanceof ApiError && e.status === 401) nonConnecte.value = true
    else erreur.value = signaler('disponibilites', e)
  } finally {
    chargementInitial.value = false
  }
}

onMounted(initialiser)
watch(() => [props.proxyBaseUrl, props.equipeCode, props.profilCode, props.bureauCode, props.moisHorizon, props.fuseauHoraire, props.mode], () => {
  modeChoisi.value = props.mode ?? null
  void initialiser()
})

/** Le client change de mode : les disponibilités sont recalculées (en personne, le bureau demandé seul peut recevoir). */
async function changerMode(mode: ModeRencontre): Promise<void> {
  if (mode === modeChoisi.value) return
  modeChoisi.value = mode
  await initialiser()
}

async function changerMois(delta: -1 | 1): Promise<void> {
  const cible = ajouterMois(moisAffiche.value, delta)
  if (comparerMois(cible, moisCourant.value) < 0 || comparerMois(cible, dernierMois.value) > 0) return
  moisAffiche.value = cible
  erreur.value = null
  chargementMois.value = true
  try {
    await chargerMois(cible)
  } catch (e) {
    erreur.value = signaler('disponibilites', e)
  } finally {
    chargementMois.value = false
  }
}

const disponibilites = computed<Record<string, number>>(() =>
  Object.fromEntries(Object.entries(parJour.value).map(([jour, liste]) => [jour, liste.length])))

const creneauxDuJour = computed(() => parJour.value[jourChoisi.value] ?? [])
const aDesCreneaux = computed(() => Object.keys(parJour.value).length > 0)
const peutReculer = computed(() => comparerMois(moisAffiche.value, moisCourant.value) > 0)
const peutAvancer = computed(() => comparerMois(moisAffiche.value, dernierMois.value) < 0)

const annonce = computed(() => {
  if (!jourChoisi.value) return ''
  const n = creneauxDuJour.value.length
  return `${n} créneau${n > 1 ? 'x' : ''} disponible${n > 1 ? 's' : ''} le ${libelleJourLong(jourChoisi.value)}.`
})

// ───────────── Choix, confirmation, annulation ─────────────

function choisirJour(jour: string): void {
  jourChoisi.value = jour
  creneauChoisi.value = null
}

function choisirCreneau(c: Creneau): void {
  creneauChoisi.value = c
  erreur.value = null
  etape.value = 'confirmation'
}

function retour(): void {
  etape.value = 'choix'
  creneauChoisi.value = null
  erreur.value = null
}

async function avecSpinner<T>(evenement: Event, action: () => Promise<T>): Promise<T> {
  const bouton = evenement.currentTarget instanceof HTMLElement ? evenement.currentTarget : null
  if (bouton) window.utd?.traitementEnCours.debuter(bouton)
  try {
    return await action()
  } finally {
    if (bouton) window.utd?.traitementEnCours.terminer(bouton)
  }
}

async function confirmer(evenement: Event): Promise<void> {
  const c = creneauChoisi.value
  if (!c) return
  erreur.value = null
  try {
    const r = await avecSpinner(evenement, () => api.value.reserver({
      equipeCode: props.equipeCode, profilCode: props.profilCode, bureauCode: props.bureauCode, debutUtc: c.debutUtc,
      mode: modeChoisi.value ?? undefined,
    }))
    reservation.value = r
    etape.value = 'confirme'
    emettre('creno-confirmed', {
      bookingId: r.bookingId, equipeCode: r.equipeCode, profilCode: r.profilCode,
      debutUtc: r.debutUtc, finUtc: r.finUtc,
      bureauAssigne: { id: r.bureauAssigne.id, code: r.bureauAssigne.code, nom: r.bureauAssigne.nom },
      estDebordement: r.estDebordement, mode: r.mode, adresse: r.bureauAssigne.adresse ?? null, teamsJoinUrl: r.teamsJoinUrl,
    })
  } catch (e) {
    const message = signaler('reservation', e)
    // Créneau pris entre-temps (409) : on recharge pour ne proposer que ce qui reste libre, puis on affiche le message.
    if (e instanceof ApiError && e.status === 409) await initialiser()
    erreur.value = message
  }
}

async function annuler(evenement: Event): Promise<void> {
  const r = reservation.value
  if (!r) return
  try {
    await avecSpinner(evenement, () => api.value.annuler(r.bookingId))
    emettre('creno-cancelled', { bookingId: r.bookingId })
    etape.value = 'annule'
  } catch (e) {
    erreur.value = signaler('annulation', e)
  }
}

// ───────────── Affichage ─────────────

const formatHeure = (iso: string, fuseau: string): string =>
  new Intl.DateTimeFormat('fr-CA', { timeZone: fuseau, hour: 'numeric', minute: '2-digit', hourCycle: 'h23' }).format(new Date(iso))

/** Heure d'un créneau dans le fuseau d'affichage (celui du bureau demandé). */
const heure = (iso: string): string => formatHeure(iso, fuseauAffiche.value)

function abreviation(fuseau: string, instant: Date): string {
  return new Intl.DateTimeFormat('fr-CA', { timeZone: fuseau, timeZoneName: 'short' }).formatToParts(instant)
    .find((p) => p.type === 'timeZoneName')?.value ?? ''
}

const abreviationFuseau = computed(() => abreviation(fuseauAffiche.value, new Date()))

/** Jour et heure du créneau retenu (volet d'information et confirmation). */
const resumeChoix = computed(() => {
  const c = creneauChoisi.value
  const r = reservation.value
  const debut = r?.debutUtc ?? c?.debutUtc
  const fin = r?.finUtc ?? c?.finUtc
  const bureau = r?.bureauAssigne ?? c?.bureauAssigne
  if (!debut || !fin || !bureau) return null
  return {
    jour: libelleJourLong(jourLocal(new Date(debut), fuseauAffiche.value)),
    heures: `${heure(debut)} – ${heure(fin)}`,
    bureau,
    // Bureau assigné dans un autre fuseau (débordement entre Montréal et les Îles-de-la-Madeleine) : on précise son heure locale.
    heureLocaleBureau: bureau.fuseauHoraire !== fuseauAffiche.value
      ? `${formatHeure(debut, bureau.fuseauHoraire)} ${abreviation(bureau.fuseauHoraire, new Date(debut))} (${libelleFuseau(bureau.fuseauHoraire)})`
      : null,
    estDebordement: r?.estDebordement ?? c?.estDebordement ?? false,
    adresse: bureau.adresse ?? adresseBureau.value,
  }
})

/** Libellé du mode retenu, affiché dans le volet d'information et à la confirmation. */
const libelleMode = computed(() => (enPersonne.value ? 'Rencontre en personne' : LIBELLE_VIRTUEL))
</script>

<template>
  <section class="creno-widget" :aria-busy="chargementInitial">
    <div class="creno-carte">
      <!-- Volet d'information -->
      <div class="creno-info">
        <component :is="tagTitre" class="creno-info-titre">{{ titre }}</component>
        <p v-if="description" class="creno-info-sous-titre">{{ description }}</p>
        <ul class="creno-info-liste">
          <li v-if="dureeMinutes">
            <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true" focusable="false"><circle cx="12" cy="12" r="9" fill="none" stroke="currentColor" stroke-width="2" /><path d="M12 7v5l3 2" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" /></svg>
            <span>{{ dureeMinutes }} minutes</span>
          </li>
          <li v-if="enPersonne">
            <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true" focusable="false"><path d="M12 21s-7-6.2-7-11a7 7 0 0 1 14 0c0 4.8-7 11-7 11z" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round" /><circle cx="12" cy="10" r="2.5" fill="none" stroke="currentColor" stroke-width="2" /></svg>
            <span>
              {{ libelleMode }}<template v-if="adresseBureau"> — {{ nomBureauDemande }}<br>{{ adresseBureau }}</template>
            </span>
          </li>
          <li v-else>
            <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true" focusable="false"><rect x="3" y="6" width="12" height="12" rx="2" fill="none" stroke="currentColor" stroke-width="2" /><path d="M15 10l6-3v10l-6-3z" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round" /></svg>
            <span>{{ libelleMode }}</span>
          </li>
          <li>
            <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true" focusable="false"><circle cx="12" cy="12" r="9" fill="none" stroke="currentColor" stroke-width="2" /><path d="M3 12h18M12 3c3 3 3 15 0 18M12 3c-3 3-3 15 0 18" fill="none" stroke="currentColor" stroke-width="2" /></svg>
            <span>Heures affichées : {{ libelleFuseau(fuseauAffiche) }}, {{ abreviationFuseau }}</span>
          </li>
        </ul>
        <div v-if="resumeChoix && etape !== 'choix'" class="creno-choix-resume">
          {{ resumeChoix.jour }}<br>{{ resumeChoix.heures }}
        </div>
      </div>

      <!-- Volet principal -->
      <div class="creno-principal">
        <p v-if="chargementInitial" class="creno-chargement" role="status">Chargement des disponibilités…</p>

        <div v-else-if="nonConnecte" class="creno-confirmation">
          <utd-avis type="information" titre="Connexion requise" tag-titre="h3"><p>Connectez-vous à votre portail pour prendre rendez-vous.</p></utd-avis>
        </div>

        <!-- Étape 1 : calendrier + heures -->
        <template v-else-if="etape === 'choix'">
          <utd-champ-form
            v-if="modesPermis.length > 1"
            :key="`modes-${instance}`"
            class="utd-boutons-selection-horizontal creno-modes"
            format="compact"
            libelle="Mode de rencontre"
          >
            <label>
              <input type="radio" :name="`creno-mode-${instance}`" value="virtuel" :checked="modeChoisi === 'virtuel'" @change="changerMode('virtuel')">
              <span class="option"><span class="libelle">Virtuel (Teams)</span></span>
            </label>
            <label>
              <input type="radio" :name="`creno-mode-${instance}`" value="enPersonne" :checked="modeChoisi === 'enPersonne'" @change="changerMode('enPersonne')">
              <span class="option"><span class="libelle">En personne</span></span>
            </label>
          </utd-champ-form>
          <template v-if="aDesCreneaux || chargementMois">
            <MonthCalendar
              :mois="moisAffiche"
              :disponibilites="disponibilites"
              :jour-choisi="jourChoisi"
              :aujourdhui="aujourdhui"
              :peut-reculer="peutReculer"
              :peut-avancer="peutAvancer"
              :chargement="chargementMois"
              :id-titre="`creno-mois-${instance}`"
              @choisir="choisirJour"
              @precedent="changerMois(-1)"
              @suivant="changerMois(1)"
            />
            <div class="creno-creneaux">
              <h3 class="creno-creneaux-titre">{{ jourChoisi ? libelleJourCourt(jourChoisi) : 'Choisissez un jour' }}</h3>
              <p v-if="!jourChoisi" class="creno-vide">Les jours en surbrillance ont des créneaux disponibles.</p>
              <button v-for="c in creneauxDuJour" :key="c.debutUtc" type="button" class="creno-creneau" @click="choisirCreneau(c)">
                {{ heure(c.debutUtc) }}
                <span class="creno-creneau-bureau">{{ c.bureauAssigne.nom }}</span>
              </button>
              <p class="utd-sr-only" aria-live="polite">{{ annonce }}</p>
            </div>
          </template>
          <div v-else-if="!erreur" class="creno-confirmation">
            <utd-avis type="information" titre="Aucune disponibilité" tag-titre="h3">
              <p>Aucun créneau n'est disponible dans les prochains mois. Veuillez réessayer plus tard.</p>
            </utd-avis>
          </div>
        </template>

        <!-- Étape 2 : confirmation (le mode virtuel et le bureau voisin retenu sont indiqués AVANT de confirmer) -->
        <div v-else-if="etape === 'confirmation' && resumeChoix" class="creno-confirmation">
          <h3>Confirmer votre rendez-vous</h3>
          <ul class="creno-resume">
            <li><strong>{{ resumeChoix.jour }}</strong></li>
            <li>{{ resumeChoix.heures }} ({{ abreviationFuseau }})<template v-if="dureeMinutes"> · {{ dureeMinutes }} minutes</template></li>
            <li v-if="enPersonne">
              Mode : en personne.<br>
              <strong>{{ resumeChoix.bureau.nom }}</strong><template v-if="resumeChoix.adresse"><br>{{ resumeChoix.adresse }}</template>
            </li>
            <template v-else>
              <li>Mode : {{ libelleMode }}. Le lien de la rencontre vous sera fourni dès la confirmation.</li>
              <li>Bureau responsable : {{ resumeChoix.bureau.nom }}<template v-if="resumeChoix.heureLocaleBureau"> — heure locale du bureau : {{ resumeChoix.heureLocaleBureau }}</template></li>
            </template>
          </ul>
          <utd-avis v-if="resumeChoix.estDebordement" type="avertissement" titre="Rendez-vous dans un bureau voisin" tag-titre="h4">
            <p>
              Le bureau demandé ({{ bureauDemandeCode }}) ne peut pas vous accueillir à ce moment.
              Ce rendez-vous serait pris en charge par le <strong>{{ resumeChoix.bureau.nom }}</strong>.
            </p>
          </utd-avis>
          <div class="utd-zone-boutons">
            <button type="button" class="utd-btn primaire" @click="confirmer">
              {{ resumeChoix.estDebordement ? `Confirmer avec le ${resumeChoix.bureau.nom}` : 'Confirmer le rendez-vous' }}
            </button>
            <button type="button" class="utd-btn secondaire" @click="retour">Choisir une autre heure</button>
          </div>
        </div>

        <!-- Étape 3 : confirmé -->
        <div v-else-if="etape === 'confirme' && reservation" class="creno-confirmation">
          <utd-avis type="succes" titre="Rendez-vous confirmé" tag-titre="h3">
            <p v-if="resumeChoix"><strong>{{ resumeChoix.jour }}</strong>, {{ resumeChoix.heures }}.</p>
            <template v-if="reservation.mode === 'enPersonne'">
              <p>Mode : en personne. Présentez-vous au <strong>{{ reservation.bureauAssigne.nom }}</strong><template v-if="reservation.bureauAssigne.adresse"> :<br>{{ reservation.bureauAssigne.adresse }}</template>.</p>
            </template>
            <template v-else>
              <p>Mode : {{ LIBELLE_VIRTUEL }}.</p>
              <p>Bureau responsable : {{ reservation.bureauAssigne.nom }}<template v-if="reservation.estDebordement"> (bureau voisin du bureau demandé)</template>.</p>
            </template>
            <p v-if="reservation.teamsJoinUrl">
              <a :href="reservation.teamsJoinUrl" target="_blank" rel="noopener noreferrer">Rejoindre la rencontre Microsoft Teams</a>
            </p>
          </utd-avis>
          <div class="utd-zone-boutons">
            <button type="button" class="utd-btn secondaire" @click="annuler">Annuler ce rendez-vous</button>
            <button type="button" class="utd-btn tertiaire" @click="initialiser">Prendre un autre rendez-vous</button>
          </div>
        </div>

        <div v-else-if="etape === 'annule'" class="creno-confirmation">
          <utd-avis type="information" titre="Rendez-vous annulé" tag-titre="h3"><p>Votre rendez-vous a été annulé.</p></utd-avis>
          <div class="utd-zone-boutons">
            <button type="button" class="utd-btn primaire" @click="initialiser">Prendre un nouveau rendez-vous</button>
          </div>
        </div>

        <div v-if="erreur" class="creno-erreur">
          <utd-avis type="erreur" titre="Une erreur est survenue" tag-titre="h3" focus="true">
            <p><strong>{{ erreur.titre }}</strong> — {{ erreur.detail }}</p>
          </utd-avis>
        </div>
      </div>
    </div>
  </section>
</template>
