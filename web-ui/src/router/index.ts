import { createRouter, createWebHashHistory } from 'vue-router';

export const router = createRouter({
  history: createWebHashHistory(),
  routes: [
    {
      path: '/',
      name: 'studio',
      component: () => import('@/views/BuildStudio/BuildStudioView.vue'),
      meta: { title: '目标构筑' },
    },
    {
      path: '/my-build',
      name: 'my-build',
      component: () => import('@/views/BuildStudio/BuildStudioView.vue'),
      meta: { title: '我的构筑' },
    },
    {
      path: '/hub',
      name: 'hub',
      component: () => import('@/views/BuildsHub/BuildsHubView.vue'),
      meta: { title: 'BD 大厅' },
    },
    {
      path: '/affixes',
      name: 'affixes',
      component: () => import('@/views/AffixWorkbench/AffixWorkbenchView.vue'),
      meta: { title: '词缀工作台' },
    },
    {
      path: '/guide',
      name: 'guide',
      component: () => import('@/views/SeasonGuide/SeasonGuideView.vue'),
      meta: { title: 'S16 赛季指南' },
    },
    {
      path: '/telemetry',
      name: 'telemetry',
      component: () => import('@/views/Telemetry/TelemetryView.vue'),
      meta: { title: '刷图监控' },
    },
    {
      path: '/trade',
      name: 'trade',
      component: () => import('@/views/Trade/TradeView.vue'),
      meta: { title: '交易监控' },
    },
    {
      path: '/settings',
      name: 'settings',
      component: () => import('@/views/Settings/SettingsView.vue'),
      meta: { title: '系统设置' },
    },
    {
      path: '/__gallery',
      name: 'gallery',
      component: () => import('@/views/GalleryView.vue'),
      meta: { title: 'UI 组件画廊' },
    },
    {
      path: '/:pathMatch(.*)*',
      redirect: '/',
    },
  ],
});
