import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { TooltipProvider } from 'reka-ui';
import { describe, expect, it } from 'vitest';
import { createMemoryHistory, createRouter } from 'vue-router';
import { AppSelect } from '@/components/ui';
import { useStudioStore } from '@/stores/studio';
import BuildStudioView from '@/views/BuildStudio/BuildStudioView.vue';
import GuideTab from '@/views/BuildStudio/GuideTab.vue';

describe('BuildStudioView (Phase 1)', () => {
  it('loads build context, renders overview & all 6 tabs, supports paragon jump and live drawer', async () => {
    const pinia = createPinia();
    setActivePinia(pinia);

    const router = createRouter({
      history: createMemoryHistory(),
      routes: [
        { path: '/', component: BuildStudioView },
        { path: '/my-build', component: BuildStudioView },
      ],
    });
    await router.push('/');
    await router.isReady();

    const wrapper = mount(
      {
        components: { TooltipProvider, BuildStudioView },
        template: '<TooltipProvider><BuildStudioView /></TooltipProvider>',
      },
      {
        global: {
          plugins: [pinia, router],
        },
      },
    );

    await flushPromises();
    const studio = useStudioStore();
    expect(studio.context).not.toBeNull();
    expect(wrapper.text()).toContain('目标装备');
    expect(wrapper.text()).toContain('构筑阶段');
    const originalOverview = wrapper.findAll('button').find(button => button.text() === '原版总览');
    expect(originalOverview).toBeDefined();
    await originalOverview!.trigger('click');
    expect(wrapper.text()).toContain('目标配装');
    expect(wrapper.text()).toContain('我的装备');
    expect(wrapper.text()).toContain('赫拉迪姆护身符');
    expect(wrapper.text()).toContain('符文之语连携');

    expect(wrapper.text()).not.toContain('目标 BD 阶段');
    const mode = wrapper.get('[aria-label="装备来源"]');
    await mode.findAll('button')[1].trigger('click');
    expect(wrapper.get('[data-slot-key="gloves"]').text()).toContain('未录入');
    expect(wrapper.get('[data-slot-key="gloves"]').find('.bg-status-danger').exists()).toBe(false);
    await mode.findAll('button')[0].trigger('click');

    const slots = studio.context!.slots;
    studio.context!.slots = [];
    await flushPromises();
    expect(wrapper.text()).toContain('当前阶段暂无装备');
    expect(wrapper.find('[data-slot-key]').exists()).toBe(false);
    studio.context!.slots = slots;
    await flushPromises();
    expect(wrapper.text()).not.toContain('当前阶段暂无装备');

    const glyph = studio.context!.paragon.boards.find(board => board.glyph)?.glyph;
    expect(glyph).toBeTruthy();
    glyph!.rank = 0;
    await flushPromises();
    expect(wrapper.text()).not.toContain('Lv.0');

    // Jump to Paragon board
    studio.jumpToParagonBoard('Paragon_Sorc_03');
    await flushPromises();
    expect(studio.activeTab).toBe('paragon');
    expect(wrapper.text()).toContain('旋转 3 次');

    expect(wrapper.text()).not.toContain('Lv.0');
    glyph!.rank = 42;
    await flushPromises();
    expect(wrapper.text()).toContain('Lv.42');

    // Toggle node check
    studio.toggleParagonNodeChecked('Paragon_Sorc_03', 10, 10);
    expect(studio.isParagonNodeChecked('Paragon_Sorc_03', 10, 10)).toBe(true);

    // Switch through Skills, WarPlan, Guide, AffixChecklist
    studio.activeTab = 'skills';
    await flushPromises();
    expect(wrapper.text()).toContain('主动技能动作条');

    studio.activeTab = 'warplan';
    await flushPromises();
    expect(wrapper.text()).toContain('9 大玩法树');

    studio.activeTab = 'guide';
    await flushPromises();
    expect(wrapper.text()).toContain('构筑核心机制与手法');

    studio.activeTab = 'affixes';
    await flushPromises();
    expect(wrapper.text()).toContain('汹涌风暴威能');

    await router.push('/my-build');
    await flushPromises();
    expect(wrapper.text()).toContain('游戏内实机提取构筑');
    const stageSelect = wrapper.findAllComponents(AppSelect).find(select => select.props('label') === '切换构筑阶段');
    expect(stageSelect).toBeDefined();
    const next = studio.context!.variants.find(stage => !stage.isSelected)!;
    stageSelect!.vm.$emit('update:modelValue', next.id ?? next.name);
    await flushPromises();
    expect(studio.context!.variantName).toBe(next.name);
    expect(router.currentRoute.value.path).toBe('/my-build');
    expect(wrapper.text()).toContain('外站目标 BD 参考方案');
    expect(wrapper.text()).toContain('发给 AI 构筑对比与提升路线诊断');

    // Open Live Snapshot Drawer
    studio.openSlotInDrawer('helm');
    await flushPromises();
    expect(studio.drawerOpen).toBe(true);
    expect(document.body.textContent).toContain('实机装备对比与短板诊断');
    expect(document.body.textContent).toContain('78%');
  });

  it('sanitizes unsafe HTML script tags in GuideTab while preserving skill mentions', () => {
    const wrapper = mount(GuideTab, {
      props: {
        guide: {
          sections: [
            {
              id: 'sec1',
              title: '安全攻略测试',
              scope: 'build',
              htmlContent: '<p>核心技能 [暴风雪] 输出<script>window.__xss=1</script><img src=x onerror=alert(1) /></p>',
            },
          ],
        },
        skillLookup: {
          暴风雪: {
            name: '暴风雪',
            rank: 5,
            description: '召唤凛冽暴风雪',
            category: '核心与掌控',
          },
        },
      },
    });

    const html = wrapper.html();
    expect(html).not.toContain('<script');
    expect(html).not.toContain('onerror');
    expect(html).toContain('d4c-skill-mention');
    expect(wrapper.text()).toContain('[暴风雪]');
  });
});
