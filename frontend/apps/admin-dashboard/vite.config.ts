import vue from '@vitejs/plugin-vue'
import { defineConfig } from 'vite'

export default defineConfig({
  plugins: [
    // Les balises utd-* sont des éléments personnalisés (UTD 5.1.0b), pas des composants Vue.
    vue({ template: { compilerOptions: { isCustomElement: (tag) => tag.startsWith('utd-') } } }),
  ],
  server: {
    port: 5173,
    // Développement : l'API Creno.Api tourne sur 5006 ; le navigateur ne parle qu'à Vite (même origine).
    proxy: { '/api': { target: process.env.CRENO_API_URL ?? 'http://localhost:5006', changeOrigin: true } },
  },
  // Compatibilité UTD : Chrome/Edge 94+, Safari/iOS 15+.
  build: { target: ['chrome94', 'edge94', 'safari15'] },
})
