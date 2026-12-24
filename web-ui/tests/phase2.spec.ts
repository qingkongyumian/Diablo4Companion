import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { TooltipProvider } from 'reka-ui';
import { describe, expect, it } from 'vitest';
import { createMemoryHistory, createRouter } from 'vue-router';
import { useAffixesStore } from '@/stores/affixes';
import { useHubStore } from '@/stores/hub';
import { buildLibrary, preferredRow } from '@/lib/buildLibrary';
import AffixWorkbenchView from '@/views/AffixWorkbench/AffixWorkbenchView.vue';
import BuildsHubView from '@/views/BuildsHub/BuildsHubView.vue';

function createTestRouter() {
  return createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<div />' } },
      { path: '/hub', component: BuildsHubView },
      { path: '/affixes', component: AffixWorkbenchView },
    ],
  });
}

describe('Phase 2: BuildsHub & AffixWorkbench', () => {
  it('lists downloaded builds alongside saved stages without duplicating partial imports', async () => {
    setActivePinia(createPinia());
    const hub = useHubStore();
    await hub.loadAll();
    const preset = { ...hub.presets[0], isActive: true };
    const stage = { id: 'first', name: '开荒', gearCount: 1, paragonCount: 0, paragonPoints: 0, affixCount: 2 };
    const build = {
      id: 'same', name: 'Ball Lightning', date: '', source: 'D4Builds', sourceName: 'D4Builds',
      stages: [stage, { ...stage, id: 'end', name: '终局' }], variants: ['开荒', '终局'], lastStageId: 'end',
    };
    const groups = buildLibrary([preset], [
      build, { ...build, source: 'Maxroll', stages: [{ ...stage, presetName: preset.name }, build.stages[1]] },
    ]);
    expect(groups).toHaveLength(2);
    expect(groups[0].key).not.toBe(groups[1].key);
    expect(preferredRow(groups[0]).id).toBe('end');
    expect(groups[1].rows).toHaveLength(2);
    expect(groups[1].rows[1].preset).toBeUndefined();
    expect(preferredRow(groups[1]).preset).toBe(preset);
  });

  it('BuildsHub renders community portals, presets, supports share code import and URL detection', async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    const router = createTestRouter();
    await router.push('/hub');
    await router.isReady();

    const wrapper = mount(
      {
        components: { TooltipProvider, BuildsHubView },
        template: '<TooltipProvider><BuildsHubView /></TooltipProvider>',
      },
      {
        global: {
          plugins: [pinia, router],
        },
      },
    );

    await flushPromises();
    const hub = useHubStore();
    expect(hub.presets.length).toBeGreaterThan(0);
    expect(wrapper.text()).toContain('BD 大厅');
    expect(wrapper.text()).toContain('我的方案库');

    expect(hub.section).toBe('presets');
    const selected = wrapper.get('aside button[aria-pressed=true]').text();
    await wrapper.findAll('button').find(button => button.text() === '导入构筑')!.trigger('click');
    await flushPromises();
    expect(document.querySelector('[role=dialog]')?.textContent).toContain('社区网站');
    expect(wrapper.get('aside button[aria-pressed=true]').text()).toBe(selected);
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    await flushPromises();
    expect(hub.section).toBe('presets');
    expect(wrapper.text()).not.toContain('精选');
    hub.section = 'presets';
    // Search presets
    hub.presetQuery = '暴风雪';
    await flushPromises();
    expect(hub.filteredPresets.length).toBeGreaterThan(0);
    hub.presetQuery = '';

    hub.presets.unshift({
      ...hub.presets[0], name: 'Dread Claws - AUTO BOMBER', linkedBuildId: 'warlock',
      sourceSite: 'Mobalytics', sourceVariantName: 'Speed Mogger HC',
    });
    await flushPromises();
    expect(wrapper.text()).toContain('Dread Claws - AUTO BOMBER');
    await wrapper.findAll('button').find(button => button.text().includes('Dread Claws - AUTO BOMBER'))!.trigger('click');
    expect(wrapper.text()).toContain('Speed Mogger HC');

    // Import D4C1 share code directly via store action & verify preset appears
    const importedName = await hub.importShareCode('D4C1:eyJuIjoiU2hhcmVkIn0', '分享码单元测试BD');
    await flushPromises();
    expect(importedName).toBe('分享码单元测试BD');
    expect(wrapper.text()).toContain('分享码单元测试BD');

    // Switch to URL import section & detect D2Core link
    hub.section = 'import';
    await hub.detectUrl('https://www.d2core.com/d4/planner?bd=25I3');
    await flushPromises();
    expect(hub.detectedUrl?.detected).toBe(true);
    expect(hub.detectedUrl?.source).toBe('D2Core');
    expect(document.querySelector('[role=dialog]')?.textContent).toContain('暗黑核 (D2Core) · ID 25I3');
    await hub.startDownload();
    expect(hub.importMessage).toContain('已导入');
    await expect(hub.startDownload('!')).rejects.toThrow();
    expect(hub.downloading).toBe(false);
    expect(hub.importMessage).toContain('导入失败');
  });

  it('AffixWorkbench uses virtual scrolling over 1,000+ affixes, toggles slot rules and queries enchant pool', async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    const router = createTestRouter();
    await router.push('/affixes');
    await router.isReady();

    const wrapper = mount(
      {
        components: { TooltipProvider, AffixWorkbenchView },
        template: '<TooltipProvider><AffixWorkbenchView /></TooltipProvider>',
      },
      {
        global: {
          plugins: [pinia, router],
        },
      },
    );

    await flushPromises();
    const store = useAffixesStore();
    expect(store.catalog?.affixes.length).toBeGreaterThanOrEqual(1000);

    // Virtualizer should render only a small visible slice (< 60 rows) even though 1,050 items exist
    const renderedRows = wrapper.findAll('[data-index]');
    expect(renderedRows.length).toBeGreaterThan(0);
    expect(renderedRows.length).toBeLessThan(60);

    // Search narrows items instantly
    store.searchQuery = '冷却时间缩短';
    await flushPromises();
    expect(store.filteredAffixes.length).toBeGreaterThan(0);
    expect(store.filteredAffixes.length).toBeLessThan(50);

    // Toggle helm slot on Cooldown_Reduction via UI button click
    const helmBtn = wrapper.find('[data-index="0"] button[data-slot="helm"]');
    expect(helmBtn.exists()).toBe(true);
    const hadHelmBefore = (store.affixRuleMap.get('Cooldown_Reduction') ?? []).some((r) => r.type === 'helm');
    await helmBtn.trigger('click');
    await flushPromises();
    const hasHelmAfter = (store.affixRuleMap.get('Cooldown_Reduction') ?? []).some((r) => r.type === 'helm');
    expect(hasHelmAfter).toBe(!hadHelmBefore);

    // Open Enchant Pool drawer and verify probability + groups render
    await store.openEnchantPool('ring');
    await flushPromises();
    expect(store.enchantPoolOpen).toBe(true);
    expect(document.body.textContent).toContain('秘术师附魔 / 回火词缀池');
    expect(document.body.textContent).toContain('单次洗出估值');
  });
});
