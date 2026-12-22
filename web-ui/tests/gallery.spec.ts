import { createPinia, setActivePinia } from 'pinia';
import { mount } from '@vue/test-utils';
import { TooltipProvider } from 'reka-ui';
import { describe, expect, it } from 'vitest';
import { createMemoryHistory, createRouter } from 'vue-router';
import GalleryView from '@/views/GalleryView.vue';
import { useAppStore } from '@/stores/app';

describe('GalleryView (/__gallery)', () => {
  it('renders tokens, UI primitives, D4 domain components, and populates bootstrap info', async () => {
    const pinia = createPinia();
    setActivePinia(pinia);

    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ path: '/__gallery', component: GalleryView }],
    });
    await router.push('/__gallery');
    await router.isReady();

    const store = useAppStore();
    await store.loadBootstrap();

    const wrapper = mount(
      {
        components: { TooltipProvider, GalleryView },
        template: '<TooltipProvider><GalleryView /></TooltipProvider>',
      },
      {
        global: {
          plugins: [pinia, router],
        },
      },
    );

    expect(wrapper.find('.d4-bullet--tempered + .d4-bullet--greater').exists()).toBe(true);
    expect(wrapper.text()).toContain('/__gallery');
    expect(wrapper.text()).toContain('Design Tokens 色板锁死校验');
    expect(wrapper.text()).toContain('路西昂之冠');
    expect(wrapper.text()).toContain('扎克 (Xol)');
    expect(store.bootstrap?.virtualHosts.app).toBe('https://app.d4c.local');
  });
});
