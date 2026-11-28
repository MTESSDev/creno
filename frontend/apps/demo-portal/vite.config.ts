import { existsSync, readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import vue from '@vitejs/plugin-vue'
import { defineConfig, type Plugin } from 'vite'

const bundleWidget = resolve(__dirname, '../../packages/creno-widget/dist/creno-widget.js')

/** Sert (dev) et copie (build) le bundle autonome du widget : le portail le charge par un simple `<script src="/creno-widget.js">`. */
function widgetBundle(): Plugin {
  const lire = (): Buffer => {
    if (!existsSync(bundleWidget)) throw new Error('Bundle du widget introuvable : lancez `npm run build -w @creno/widget` d\'abord.')
    return readFileSync(bundleWidget)
  }
  return {
    name: 'creno-widget-bundle',
    configureServer(server) {
      server.middlewares.use('/creno-widget.js', (_req, res) => {
        res.setHeader('Content-Type', 'text/javascript; charset=utf-8')
        res.setHeader('Cache-Control', 'no-store')
        res.end(lire())
      })
    },
    generateBundle() {
      this.emitFile({ type: 'asset', fileName: 'creno-widget.js', source: lire() })
    },
  }
}

export default defineConfig({
  plugins: [
    // utd-* : composants UTD ; creno-widget : Web Component de Créno.
    vue({ template: { compilerOptions: { isCustomElement: (tag) => tag.startsWith('utd-') || tag === 'creno-widget' } } }),
    widgetBundle(),
  ],
  server: {
    port: 5174,
    // Le portail ne parle qu'à son propre BFF (même origine, cookie de session SameSite=Strict).
    proxy: { '/portal-bff': { target: process.env.PORTAL_BFF_URL ?? 'http://localhost:5007', changeOrigin: true } },
  },
  build: { target: ['chrome94', 'edge94', 'safari15'] },
})
