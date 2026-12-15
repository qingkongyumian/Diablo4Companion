import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { TooltipProvider } from 'reka-ui';
import { createMemoryHistory, createRouter } from 'vue-router';
import { expect, it } from 'vitest';
import { mergeReview, ruleSlot } from '@/lib/buildReview';
import { useStudioStore } from '@/stores/studio';
import CompareAiTab from '@/views/BuildStudio/CompareAiTab.vue';

it('previews trimmed unique OCR lines in the same order as the native scanner', () => {
  expect(mergeReview('火盾\r\n传送术', ' 火盾 \n 魔宠\n魔宠\n')).toEqual({
    additions: ['魔宠'], merged: '火盾\n传送术\n魔宠',
  });
  expect(ruleSlot('ring2')).toBe('ring');
  expect(ruleSlot('offhand')).toBe('offhand');
});

it('retains corrected OCR text across events and isolates unsaved edits by profile', async () => {
  const pinia = createPinia();
  setActivePinia(pinia);
  const router = createRouter({ history: createMemoryHistory(), routes: [{ path: '/', component: CompareAiTab }] });
  const studio = useStudioStore();
  await studio.initialize();
  studio.advisorState!.pageDrafts[0] = '识别行';
  const wrapper = mount({ components: { TooltipProvider, CompareAiTab },
    template: '<TooltipProvider><CompareAiTab /></TooltipProvider>' }, { global: { plugins: [pinia, router] } });
  const manual = 'textarea[aria-label="编辑当前页实机资料"]';
  const draft = 'textarea[aria-label="核对扫描草稿"]';
  await wrapper.get(manual).setValue('未保存的实机数据');
  await wrapper.get(draft).setValue('校对行');
  studio.advisorState!.pageDrafts[0] = '识别行\n新行';
  await flushPromises();
  expect(wrapper.get<HTMLTextAreaElement>(draft).element.value).toBe('校对行');
  expect(wrapper.text()).toContain('扫描已有新内容');
  const original = studio.diagnostics!.activeProfile;
  studio.diagnostics!.activeProfile = '第二个角色';
  await flushPromises();
  expect(wrapper.get<HTMLTextAreaElement>(manual).element.value).not.toBe('未保存的实机数据');
  studio.diagnostics!.activeProfile = original;
  await flushPromises();
  expect(wrapper.get<HTMLTextAreaElement>(manual).element.value).toBe('未保存的实机数据');
  wrapper.unmount();
});
