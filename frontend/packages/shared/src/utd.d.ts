/**
 * Déclarations minimales de l'API JS globale `window.utd` (UTD 5.1.0b), limitées à ce que Créno emploie.
 * Chargée par un `<script src>` classique : ne jamais l'importer depuis un bundler.
 */
export {}

interface UtdMessageParams {
  type?: 'information' | 'avertissement' | 'succes' | 'erreur'
  titre: string
  corps: string
  texteBoutonPrimaire?: string
  texteBoutonSecondaire?: string
  texteBoutonFermer?: string
  estBoutonsTexteLong?: boolean
  idControleFocusFermeture?: string
}

interface UtdNotificationParams {
  type?: 'positif' | 'negatif' | 'neutre' | 'avertissement'
  titre?: string
  message: string
  delaiFermeture?: number
  texteBoutonFermer?: string
}

declare global {
  interface Window {
    utd: {
      message: { afficher(params: UtdMessageParams): Promise<'primaire' | 'secondaire' | 'boutonFermer' | 'escape'> }
      dialogue: { afficher(idDialogue: string, idControleFocusFermeture?: string): void; masquer(idDialogue: string, idControleFocusFermeture?: string): void }
      notification: { emettre(params: UtdNotificationParams): void }
      traitementEnCours: {
        debuter(bouton: HTMLElement, avecOverlay?: boolean): void
        terminer(bouton: HTMLElement, texteLecteurEcran?: string, restaurerFocus?: boolean): void
        debuterGlobal(textePrincipal?: string, texteSecondaire?: string): void
        terminerGlobal(texteLecteurEcran?: string, restaurerFocus?: boolean): Promise<void>
      }
      tables: { initialiserScrollTables(conteneur?: Element): void }
      ajusterAccessibiliteLiens(arg?: unknown, conteneur?: Element): void
    }
  }
}
