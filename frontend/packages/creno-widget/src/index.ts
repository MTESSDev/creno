import { defineCustomElement } from 'vue'
import CrenoWidget from './CrenoWidget.ce.vue'
import css from './widget.css?inline'

/**
 * `<creno-widget proxy-base-url="/portal-bff/creno" equipe-code="EQUIPE_A" profil-code="OE" bureau-code="001">`
 *
 * Light DOM (`shadowRoot: false`) : le widget hérite du CSS UTD de la page hôte et emploie ses composants `utd-*`.
 * Événements natifs (bubbles) : `creno-confirmed`, `creno-cancelled`, `creno-error`.
 */
/** Le widget est en light DOM : ses styles (préfixés « creno- ») sont ajoutés une seule fois au <head> de la page hôte. */
function injecterStyles(): void {
  if (document.head.querySelector('style[data-creno-widget]')) return
  const style = document.createElement('style')
  style.setAttribute('data-creno-widget', '')
  style.textContent = css
  document.head.appendChild(style)
}

injecterStyles()

export const CrenoWidgetElement = defineCustomElement(CrenoWidget, { shadowRoot: false })

if (!customElements.get('creno-widget')) customElements.define('creno-widget', CrenoWidgetElement)
