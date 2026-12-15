import { mount } from '@vue/test-utils';
import { expect, it } from 'vitest';
import D4ItemTooltip from '@/components/d4/D4ItemTooltip.vue';

it('renders item ranges, lore and every socket without the loadout slot number', () => {
  const socket = { type: 'gem' as const, name: '黄宝石', effect: '+150 点智力', iconUrl: '' };
  const card = mount(D4ItemTooltip, {
    props: {
      name: '示例', slotName: '戒指 1 · Ring', rarity: 'mythic', greaterCount: 1,
      affixes: [{ label: '14% 冷却时间缩减 [8.8 - 14.0]%', value: null }],
      sockets: [socket, socket], flavorText: '背景故事',
      aspectDescription: '提高 [4.5 - 6.5]%，最多 10 次。',
    },
  });
  expect(card.text()).toContain('先祖神话暗金戒指');
  expect(card.text()).not.toContain('戒指 1');
  expect(card.text()).toContain('[8.8 - 14.0]%');
  expect(card.text()).toContain('提高 [4.5 - 6.5]%，最多 10 次。');
  expect(card.text()).toContain('背景故事');
  expect(card.findAll('.d4-socket-ring')).toHaveLength(2);
});
