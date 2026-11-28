import vue from '@vitejs/plugin-vue'
import { defineConfig } from 'vite'

/**
 * Bundle autonome : un seul fichier JS (Vue inclus), à charger par `<script src>` dans le portail hôte.
 * Le widget n'embarque pas UTD : la page hôte charge UTD 5.1 (CSS + JS) et le widget en utilise les composants.
 */
export default defineConfig({
  plugins: [
    vue({ template: { compilerOptions: { isCustomElement: (tag) => tag.startsWith('utd-') } } }),
  ],
  define: { 'process.env.NODE_ENV': JSON.stringify('production') },
  build: {
    target: ['chrome94', 'edge94', 'safari15'],
    lib: {
      entry: 'src/index.ts',
      name: 'CrenoWidget',
      formats: ['iife'],
      fileName: () => 'creno-widget.js',
    },
    cssCodeSplit: false,
    emptyOutDir: true,
  },
})
