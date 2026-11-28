import type { HttpClient } from './http'
import type {
  AffectationAgent, AgentAffecte, AgentCatalogue, AgentDisponible, BureauConfig, BureauConfigModification, Dashboard, Equipe,
  ListeParams, Page, Profil, ProfilCreation, ProfilModification, RapportImport, Statistiques,
} from './types'

/** Appels de l'API de gestion limités à une équipe : `equipeId` est injecté dans chaque route. */
export interface EquipeApi {
  dashboard(date?: string): Promise<Dashboard>
  statistiques(du?: string, au?: string): Promise<Statistiques>
  profils(): Promise<Profil[]>
  creerProfil(profil: ProfilCreation): Promise<Profil>
  modifierProfil(profilId: number, profil: ProfilModification): Promise<Profil>
  /** Remplacement COMPLET des agents du profil (import) ; l'interface utilise les routes incrémentales ci-dessous. */
  affecterAgents(profilId: number, agents: AffectationAgent[]): Promise<Profil>
  agentsDuProfil(profilId: number, params?: ListeParams): Promise<Page<AgentAffecte>>
  agentsDisponibles(profilId: number, params?: ListeParams): Promise<Page<AgentDisponible>>
  ajouterAgents(profilId: number, agents: AffectationAgent[]): Promise<{ ajoutes: number; modifies: number }>
  ajouterAgentsParFiltre(profilId: number, filtre: { q?: string; bureauId?: number; priorite: number }): Promise<{ ajoutes: number }>
  /** Import d'une liste brute de courriels (« ; », lignes, champ « À » d'Outlook). `simuler` : analyse seulement. */
  importerAgents(profilId: number, demande: { liste: string; priorite: number; remplacer: boolean; simuler: boolean }): Promise<RapportImport>
  modifierPriorite(profilId: number, agentId: number, priorite: number): Promise<void>
  retirerAgents(profilId: number, agentIds: number[]): Promise<{ retires: number }>
  bureaux(): Promise<BureauConfig[]>
  modifierBureauConfig(bureauId: number, config: BureauConfigModification): Promise<BureauConfig>
  annulerRendezVous(rendezVousId: string): Promise<void>
}

export interface AdminApi {
  equipes(): Promise<Equipe[]>
  agents(params?: ListeParams): Promise<Page<AgentCatalogue>>
  forEquipe(equipeId: number): EquipeApi
}

export function createAdminApi(http: HttpClient): AdminApi {
  return {
    equipes: () => http.get<Equipe[]>('/api/admin/equipes'),
    agents: (params) => http.get<Page<AgentCatalogue>>('/api/admin/agents', { ...params }),
    forEquipe(equipeId) {
      const base = `/api/admin/equipes/${equipeId}`
      return {
        dashboard: (date) => http.get<Dashboard>(`${base}/dashboard`, { date }),
        statistiques: (du, au) => http.get<Statistiques>(`${base}/statistiques`, { du, au }),
        profils: () => http.get<Profil[]>(`${base}/profils`),
        creerProfil: (profil) => http.post<Profil>(`${base}/profils`, profil),
        modifierProfil: (profilId, profil) => http.put<Profil>(`${base}/profils/${profilId}`, profil),
        affecterAgents: (profilId, agents) => http.put<Profil>(`${base}/profils/${profilId}/agents`, { agents }),
        agentsDuProfil: (profilId, params) => http.get<Page<AgentAffecte>>(`${base}/profils/${profilId}/agents`, { ...params }),
        agentsDisponibles: (profilId, params) => http.get<Page<AgentDisponible>>(`${base}/profils/${profilId}/agents-disponibles`, { ...params }),
        ajouterAgents: (profilId, agents) => http.post(`${base}/profils/${profilId}/agents`, { agents }),
        ajouterAgentsParFiltre: (profilId, filtre) => http.post(`${base}/profils/${profilId}/agents/par-filtre`, filtre),
        importerAgents: (profilId, demande) => http.post<RapportImport>(`${base}/profils/${profilId}/agents/importer`, demande),
        modifierPriorite: (profilId, agentId, priorite) => http.put<void>(`${base}/profils/${profilId}/agents/${agentId}`, { priorite }),
        retirerAgents: (profilId, agentIds) => http.post(`${base}/profils/${profilId}/agents/retirer`, { agentIds }),
        bureaux: () => http.get<BureauConfig[]>(`${base}/bureaux`),
        modifierBureauConfig: (bureauId, config) =>
          http.put<BureauConfig>(`${base}/bureaux/${bureauId}/config`, config),
        annulerRendezVous: (rendezVousId) => http.delete(`${base}/rendez-vous/${rendezVousId}`),
      }
    },
  }
}
