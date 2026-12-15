import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { TooltipProvider } from 'reka-ui';
import { describe, expect, it } from 'vitest';
import { createMemoryHistory, createRouter } from 'vue-router';
import BossPartyDrawer from '@/components/tools/BossPartyDrawer.vue';
import ItemCompareDrawer from '@/components/tools/ItemCompareDrawer.vue';
import RuneCraftDrawer from '@/components/tools/RuneCraftDrawer.vue';
import WorldEventRailStrip from '@/components/tools/WorldEventRailStrip.vue';
import { useSeasonStore } from '@/stores/season';
import { useSettingsStore } from '@/stores/settings';
import { useTelemetryStore } from '@/stores/telemetry';
import { useToolsStore } from '@/stores/tools';
import { useTradeStore } from '@/stores/trade';
import SeasonGuideView from '@/views/SeasonGuide/SeasonGuideView.vue';
import SettingsView from '@/views/Settings/SettingsView.vue';
import TelemetryView from '@/views/Telemetry/TelemetryView.vue';
import TradeView from '@/views/Trade/TradeView.vue';

async function makeRouter(initialPath: string) {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<div />' } },
      { path: '/hub', component: { template: '<div />' } },
      { path: '/affixes', component: { template: '<div />' } },
      { path: '/guide', component: SeasonGuideView },
      { path: '/settings', component: SettingsView },
      { path: '/telemetry', component: TelemetryView },
      { path: '/trade', component: TradeView },
    ],
  });
  await router.push(initialPath);
  await router.isReady();
  return router;
}

describe('Phase 3: SeasonGuide, Settings, Telemetry, Trade & Unified Tool Drawers', () => {
  it('SeasonGuideView loads ROI recommendations, toggles milestone and switches tabs', async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    const router = await makeRouter('/guide');

    const wrapper = mount(
      { components: { TooltipProvider, SeasonGuideView }, template: '<TooltipProvider><SeasonGuideView /></TooltipProvider>' },
      { global: { plugins: [pinia, router] } },
    );

    await flushPromises();
    const season = useSeasonStore();
    expect(season.overview).not.toBeNull();
    expect(wrapper.text()).toContain('S16 赛季指南');
    expect(wrapper.text()).toContain('地狱狂潮多线攒活体钢铁');

    const beforeDone = season.overview?.recommendation.completedCount ?? 0;
    await season.toggleMilestone('ms-helltide-boss-rush', true);
    await flushPromises();
    expect(season.overview?.recommendation.completedCount).toBe(beforeDone + 1);

    season.activeTab = 'loot';
    await flushPromises();
    expect(wrapper.text()).toContain('破碎冬镜');
  });

  it('SettingsView loads settings sections, updates OCR engine and lists hotkeys', async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    const router = await makeRouter('/settings');

    const wrapper = mount(
      { components: { TooltipProvider, SettingsView }, template: '<TooltipProvider><SettingsView /></TooltipProvider>' },
      { global: { plugins: [pinia, router] } },
    );

    await flushPromises();
    const settings = useSettingsStore();
    expect(settings.data?.general.selectedAppLanguage).toBe('zh-CN');
    expect(wrapper.text()).toContain('系统设置');

    await settings.updatePatch({ ocrEngineType: 'Tesseract' });
    await flushPromises();
    expect(settings.data?.ocr.ocrEngineType).toBe('Tesseract');

    settings.section = 'hotkeys';
    await flushPromises();
    expect(wrapper.text()).toContain('切换构筑方案');
    expect(wrapper.text()).toContain('Ctrl + F5');
  });

  it('TelemetryView renders OCR/CPU SVG polylines and supports farming lap control', async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    const router = await makeRouter('/telemetry');

    const wrapper = mount(
      { components: { TooltipProvider, TelemetryView }, template: '<TooltipProvider><TelemetryView /></TooltipProvider>' },
      { global: { plugins: [pinia, router] } },
    );

    await flushPromises();
    const telemetry = useTelemetryStore();
    expect(wrapper.findAll('polyline').length).toBe(2);
    expect(wrapper.text()).toContain('OCR 单帧识别耗时趋势');

    const beforeLap = telemetry.snapshot?.farming.lapCount ?? 0;
    await telemetry.farmingControl('lap');
    await flushPromises();
    expect(telemetry.snapshot?.farming.lapCount).toBe(beforeLap + 1);
  });

  it('TradeView lists trade watch items and supports adding new items', async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    const router = await makeRouter('/trade');

    const wrapper = mount(
      { components: { TooltipProvider, TradeView }, template: '<TooltipProvider><TradeView /></TooltipProvider>' },
      { global: { plugins: [pinia, router] } },
    );

    await flushPromises();
    const trade = useTradeStore();
    expect(trade.data?.items.length).toBe(2);
    expect(wrapper.text()).toContain('25B+ 金币');

    await trade.addItem({
      itemType: 'helm',
      value: '12B 测试',
      affixes: [{ id: 'Cooldown_Reduction', isGreater: true }],
    });
    await flushPromises();
    expect(trade.data?.items.length).toBe(3);
    expect(wrapper.text()).toContain('12B 测试');
  });

  it('WorldEventRailStrip and unified tool drawers (Compare, BossParty, RuneCraft) operate cleanly', async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    const tools = useToolsStore();
    await tools.fetchWorldEvents();

    const strip = mount(WorldEventRailStrip, {
      global: { plugins: [pinia] },
    });
    expect(strip.text()).toContain('34:12');
    expect(strip.text()).toContain('阿煞巴');

    const drawersHost = mount(
      {
        components: { TooltipProvider, ItemCompareDrawer, BossPartyDrawer, RuneCraftDrawer },
        template: '<TooltipProvider><ItemCompareDrawer /><BossPartyDrawer /><RuneCraftDrawer /></TooltipProvider>',
      },
      { global: { plugins: [pinia] } },
    );

    await tools.openDrawer('compare');
    await flushPromises();
    expect(document.body.textContent).toContain('推荐留【装备 A】');

    await tools.openDrawer('bossParty');
    await flushPromises();
    expect(document.body.textContent).toContain('4 人 Boss AA 车队追踪');
    await tools.bossPartyAction({ action: 'recordTurn' });
    await flushPromises();
    expect(tools.bossPartyState?.state.totalRuns).toBe(7);

    await tools.openDrawer('runes');
    await flushPromises();
    expect(document.body.textContent).toContain('符文之语缺口与 3 合 1 扫描');
    await tools.setRuneOwnedCount('Item_Rune_Condition_OnMove', 4);
    await flushPromises();
    const bac = tools.runesReport?.entries.find((e) => e.runeId === 'Item_Rune_Condition_OnMove');
    expect(bac?.ownedCount).toBe(4);
    drawersHost.unmount();
  });
});
