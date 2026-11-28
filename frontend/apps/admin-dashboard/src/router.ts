import { createRouter, createWebHistory } from 'vue-router'

export const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/', redirect: '/suivi' },
    { path: '/suivi', name: 'suivi', component: () => import('./views/SuiviView.vue'), meta: { titre: 'Suivi' } },
    { path: '/profils', name: 'profils', component: () => import('./views/ProfilsView.vue'), meta: { titre: 'Profils' } },
    { path: '/profils/:profilId(\\d+)/agents', name: 'profil-agents', component: () => import('./views/AgentsProfilView.vue'), meta: { titre: 'Agents du profil' } },
    { path: '/bureaux', name: 'bureaux', component: () => import('./views/BureauxView.vue'), meta: { titre: 'Bureaux' } },
    { path: '/statistiques', name: 'statistiques', component: () => import('./views/StatistiquesView.vue'), meta: { titre: 'Statistiques' } },
    { path: '/:rest(.*)*', redirect: '/suivi' },
  ],
})

router.afterEach((to) => {
  document.title = `${String(to.meta.titre ?? 'Créno')} — Créno`
})
