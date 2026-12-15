import { createRouter, createWebHashHistory } from 'vue-router';
import AffixWorkbenchView from '@/views/AffixWorkbench/AffixWorkbenchView.vue';
import BuildStudioView from '@/views/BuildStudio/BuildStudioView.vue';
import BuildsHubView from '@/views/BuildsHub/BuildsHubView.vue';
import GalleryView from '@/views/GalleryView.vue';
import HomeView from '@/views/HomeView.vue';
import SeasonGuideView from '@/views/SeasonGuide/SeasonGuideView.vue';
import SettingsView from '@/views/Settings/SettingsView.vue';
import TelemetryView from '@/views/Telemetry/TelemetryView.vue';
import TradeView from '@/views/Trade/TradeView.vue';

export const router = createRouter({
  history: createWebHashHistory(),
  routes: [
    {
      path: '/',
      name: 'studio',
      component: BuildStudioView,
      meta: { title: '目标构筑' },
    },
    {
      path: '/my-build',
      name: 'my-build',
      component: BuildStudioView,
      meta: { title: '我的构筑' },
    },
    {
      path: '/hub',
      name: 'hub',
      component: BuildsHubView,
      meta: { title: 'BD 大厅' },
    },
    {
      path: '/affixes',
      name: 'affixes',
      component: AffixWorkbenchView,
      meta: { title: '词缀工作台' },
    },
    {
      path: '/guide',
      name: 'guide',
      component: SeasonGuideView,
      meta: { title: 'S16 赛季指南' },
    },
    {
      path: '/telemetry',
      name: 'telemetry',
      component: TelemetryView,
      meta: { title: '刷图监控' },
    },
    {
      path: '/trade',
      name: 'trade',
      component: TradeView,
      meta: { title: '交易监控' },
    },
    {
      path: '/settings',
      name: 'settings',
      component: SettingsView,
      meta: { title: '系统设置' },
    },
    {
      path: '/phase0',
      name: 'phase0',
      component: HomeView,
      meta: { title: 'Phase 0 探针' },
    },
    {
      path: '/__gallery',
      name: 'gallery',
      component: GalleryView,
      meta: { title: 'UI 组件画廊' },
    },
    {
      path: '/:pathMatch(.*)*',
      redirect: '/',
    },
  ],
});
