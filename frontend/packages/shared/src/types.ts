/**
 * DTOs alignés sur Creno.Api (JSON en camelCase, enums en chaînes, dates ISO 8601).
 * Toute modification d'un contrat côté C# doit être reportée ici.
 */

// ───────────── API de réservation (/api/disponibilites, /api/reservations) ─────────────

/** Façon dont se déroule un rendez-vous : à distance (Teams) ou en personne à l'adresse du bureau. */
export type ModeRencontre = 'virtuel' | 'enPersonne'

export interface BureauRef {
  id: number
  code: string
  nom: string
  fuseauHoraire: string
  /** Adresse du bureau, fournie seulement pour une rencontre en personne. */
  adresse?: string | null
}

export interface Creneau {
  debutUtc: string
  finUtc: string
  bureauAssigne: BureauRef
  estDebordement: boolean
}

export interface DisponibilitesResponse {
  equipeCode: string
  profilCode: string
  bureauDemandeCode: string
  /** Bureau demandé : son fuseau est la référence d'affichage des heures. */
  bureauDemande: BureauRef
  dureeMinutes: number
  /** Mode des créneaux retournés. */
  mode: ModeRencontre
  /** Modes offerts par le profil : un choix est proposé au client s'il y en a deux. */
  modesPermis: ModeRencontre[]
  creneaux: Creneau[]
}

export interface ReservationResponse {
  bookingId: string
  statut: 'Confirme'
  equipeCode: string
  profilCode: string
  debutUtc: string
  finUtc: string
  bureauDemande: BureauRef
  bureauAssigne: BureauRef
  estDebordement: boolean
  mode: ModeRencontre
  teamsJoinUrl: string | null
  /** Retourné par Creno.Api ; le BFF du portail ne le relaie pas au navigateur. */
  graphEventId?: string | null
}

// ───────────── API de gestion (/api/admin/*) ─────────────

export type RoleMembre = 'Gestionnaire' | 'Agent'

export interface Equipe {
  id: number
  code: string
  nom: string
  ligneAffaires: string
  role: RoleMembre
}

export interface AgentCatalogue {
  id: number
  entraUserId: string
  nomComplet: string
  bureauId: number
  bureauCode: string
  actif: boolean
}

export type EtatCharge = 'Normal' | 'Approche' | 'Atteint' | 'Plein'

export interface ChargeBureau {
  bureauId: number
  code: string
  nom: string
  fuseauHoraire: string
  actif: boolean
  capaciteMaxJour: number
  seuilDebordementPct: number
  confirmes: number
  chargePct: number
  etat: EtatCharge
}

export interface DebordementActif {
  bureauDemandeId: number
  bureauDemandeCode: string
  bureauAssigneId: number
  bureauAssigneCode: string
  nombre: number
}

export interface RefCodeNom {
  id: number
  code: string
  nom: string
}

export type StatutRendezVous = 'EnCours' | 'Confirme' | 'Annule'

export interface RendezVousAdmin {
  id: string
  debutUtc: string
  finUtc: string
  statut: StatutRendezVous
  estDebordement: boolean
  mode: ModeRencontre
  profil: RefCodeNom
  bureauDemande: RefCodeNom
  bureauAssigne: RefCodeNom
  fuseauHoraire: string
  agentId: number
  agentNom: string
  clientReferenceExterne: string
  clientNom: string
  clientCourriel: string
}

export interface Dashboard {
  date: string
  semaineDu: string
  semaineAu: string
  bureaux: ChargeBureau[]
  debordements: DebordementActif[]
  rendezVous: RendezVousAdmin[]
}

/** Une page de résultats d'une liste volumineuse (paginée côté serveur). */
export interface Page<T> {
  total: number
  numero: number
  taillePage: number
  nbPages: number
  items: T[]
}

/** Recherche (nom ou courriel), filtre de bureau et page d'une liste d'agents. */
export interface ListeParams {
  q?: string
  bureauId?: number
  page?: number
  taillePage?: number
}

export interface AgentAffecte {
  agentId: number
  nomComplet: string
  entraUserId: string
  bureauId: number
  bureauCode: string
  actif: boolean
  priorite: number
}

/** Résultat de l'analyse (ou de l'exécution) de l'import d'une liste brute de courriels. */
export interface RapportImport {
  simulation: boolean
  courrielsLus: number
  reconnus: number
  aAjouter: number
  dejaAffectes: number
  aRetirer: number
  nbInconnus: number
  inconnus: string[]
  nbInactifs: number
  inactifs: string[]
  nbIllisibles: number
  illisibles: string[]
}

export interface AgentDisponible {
  agentId: number
  nomComplet: string
  entraUserId: string
  bureauId: number
  bureauCode: string
}

export interface Profil {
  id: number
  code: string
  nom: string
  dureeMinutes: number
  bufferAvantMinutes: number
  bufferApresMinutes: number
  actif: boolean
  /** Nombre d'agents affectés ; la liste se consulte page par page (`agentsDuProfil`). */
  nbAgents: number
  /** Modes de rencontre offerts au client (un seul, ou les deux). */
  modes: ModeRencontre[]
}

export interface ProfilCreation {
  code: string
  nom: string
  dureeMinutes: number
  bufferAvantMinutes: number
  bufferApresMinutes: number
  actif: boolean
  modes: ModeRencontre[]
}

export type ProfilModification = Omit<ProfilCreation, 'code'>

export interface AffectationAgent {
  agentId: number
  priorite: number
}

export interface CibleDebordement {
  ordre: number
  bureauId: number
  code: string
  nom: string
}

export interface BureauConfig {
  bureauId: number
  code: string
  nom: string
  fuseauHoraire: string
  /** Adresse où le client se présente pour une rencontre en personne. */
  adresse: string | null
  heureOuverture: string
  heureFermeture: string
  configure: boolean
  capaciteMaxJour: number | null
  seuilDebordementPct: number | null
  actif: boolean | null
  debordement: CibleDebordement[]
}

export interface BureauConfigModification {
  capaciteMaxJour: number
  seuilDebordementPct: number
  actif: boolean
  /** Identifiants des bureaux cibles, du plus prioritaire au moins prioritaire. */
  debordement: number[]
}

export interface TotauxStatistiques {
  total: number
  confirmes: number
  annules: number
  debordements: number
  tauxDebordementPct: number
}

export interface StatBureau {
  bureauId: number
  code: string
  nom: string
  assignes: number
  demandes: number
  debordementsRecus: number
  debordementsEnvoyes: number
  partAssignesPct: number
}

export interface StatProfil {
  profilId: number
  code: string
  nom: string
  confirmes: number
  annules: number
  debordements: number
  partPct: number
}

export interface StatAgent {
  agentId: number
  nom: string
  bureauId: number
  bureauCode: string
  confirmes: number
  partPct: number
}

export interface StatJour {
  date: string
  confirmes: number
  debordements: number
}

export interface FluxDebordement {
  bureauDemandeId: number
  bureauDemandeCode: string
  bureauAssigneId: number
  bureauAssigneCode: string
  nombre: number
}

export interface Statistiques {
  du: string
  au: string
  totaux: TotauxStatistiques
  parBureau: StatBureau[]
  parProfil: StatProfil[]
  parAgent: StatAgent[]
  parJour: StatJour[]
  flux: FluxDebordement[]
}
