import { mount } from '@vue/test-utils';
import { h } from 'vue';
import { TooltipProvider } from 'reka-ui';
import { expect, it } from 'vitest';
import D4SkillTile from '@/components/d4/D4SkillTile.vue';
import WarPlanTab from '@/views/BuildStudio/WarPlanTab.vue';

it('opens and closes a skill branch description without hover', async () => {
  const skill = {
    name: '暴风雪', id: '1', key: 'snow', isActiveSkill: true, isEquippedBar: true,
    category: '核心', rank: 2, iconUrl: '', description: '',
    mods: [{ name: '增强', description: '延长持续时间', isMajorVariant: true }],
  };
  const wrapper = mount({
    render: () => h(TooltipProvider, null, { default: () => h(D4SkillTile, { skill }) }),
  });
  const button = wrapper.get('button');
  await button.trigger('click');
  expect(wrapper.text()).toContain('延长持续时间');
  await button.trigger('click');
  expect(wrapper.text()).not.toContain('延长持续时间');
});

it('guards the war plan budget and allows undoing exactly one point', () => {
  const tree = { key: 'a', name: '深坑', budget: 2, allocatedPoints: 2, userHistory: [1, 1], iconUrl: '', connections: [],
    nodes: [{ id: 1, index: 0, x: 0, y: 0, name: '奖励', maxRanks: 3, allocatedRank: 2,
      isRoot: false, isJoint: false, iconUrl: '', descByRank: [] }] };
  const tab = mount(WarPlanTab, { props: { warPlan: { trees: [tree], sourceVariantName: '', isFallbackPeer: false } },
    global: { stubs: { D4WarPlanCanvas: true } } });
  const canvas = tab.getComponent({ name: 'D4WarPlanCanvas' });
  canvas.vm.$emit('toggleNode', 1);
  expect(tab.emitted('saveProgress')).toBeUndefined();
  canvas.vm.$emit('undo', tree);
  expect(tab.emitted('saveProgress')).toEqual([[{ treeKey: 'a', history: [1] }]]);
});
