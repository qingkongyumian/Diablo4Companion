<script setup lang="ts">
import { onBeforeUnmount, watch } from 'vue';
import { X } from 'lucide-vue-next';
import { cn } from '@/lib/cn';
import AppButton from './AppButton.vue';

interface Props {
  open: boolean;
  title: string;
  subtitle?: string;
  width?: '380' | '480';
  modal?: boolean;
  class?: string;
}

const props = withDefaults(defineProps<Props>(), {
  subtitle: undefined,
  width: '380',
  modal: true,
  class: undefined,
});

const emit = defineEmits<{
  'update:open': [value: boolean];
}>();

function close() {
  emit('update:open', false);
}

function handleKeyDown(e: KeyboardEvent) {
  if (e.key === 'Escape' && props.open) {
    e.stopPropagation();
    close();
  }
}

watch(
  () => props.open,
  (isOpen) => {
    if (typeof window === 'undefined') return;
    if (isOpen) {
      window.addEventListener('keydown', handleKeyDown);
    } else {
      window.removeEventListener('keydown', handleKeyDown);
    }
  },
  { immediate: true },
);

onBeforeUnmount(() => {
  if (typeof window !== 'undefined') {
    window.removeEventListener('keydown', handleKeyDown);
  }
});
</script>

<template>
  <Teleport to="body">
    <div v-if="open" class="fixed inset-0 z-40 pointer-events-none">
      <div
        v-if="modal"
        class="pointer-events-auto fixed inset-0 bg-surface-0/70 transition-opacity duration-200"
        @click="close"
      />
      <aside
        role="dialog"
        :aria-label="title"
        :class="
          cn(
            'pointer-events-auto fixed top-[44px] right-0 bottom-0 flex flex-col border-l border-edge-subtle bg-surface-1 transition-transform duration-220 ease-out',
            width === '480' ? 'w-[480px] max-w-full' : 'w-[380px] max-w-full',
            $props.class,
          )
        "
      >
        <header class="flex items-center justify-between gap-3 border-b border-edge-subtle px-4 py-3">
          <div class="min-w-0">
            <h2 class="truncate text-[16px] leading-[22px] font-bold text-ink-primary">
              {{ title }}
            </h2>
            <p v-if="subtitle" class="truncate text-[12px] leading-[18px] text-ink-muted">
              {{ subtitle }}
            </p>
          </div>
          <AppButton variant="icon" size="sm" tooltip="关闭抽屉 (Esc)" @click="close">
            <X class="h-4 w-4" />
          </AppButton>
        </header>

        <div class="flex-1 overflow-y-auto p-4">
          <slot />
        </div>

        <footer v-if="$slots.footer" class="border-t border-edge-subtle px-4 py-3">
          <slot name="footer" />
        </footer>
      </aside>
    </div>
  </Teleport>
</template>
