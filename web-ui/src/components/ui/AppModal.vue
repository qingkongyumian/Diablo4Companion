<script setup lang="ts">
import { ref } from 'vue';
import { X } from 'lucide-vue-next';
import {
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogOverlay,
  DialogPortal,
  DialogRoot,
  DialogTitle,
} from 'reka-ui';
import { cn } from '@/lib/cn';
import AppButton from './AppButton.vue';

interface Props {
  open: boolean;
  title: string;
  description?: string;
  size?: 'sm' | 'md' | 'lg';
  confirmLabel?: string;
  cancelLabel?: string;
  danger?: boolean;
  loading?: boolean;
}

const props = withDefaults(defineProps<Props>(), {
  description: undefined,
  size: 'md',
  confirmLabel: '确认',
  cancelLabel: '取消',
  danger: false,
  loading: false,
});

const emit = defineEmits<{
  'update:open': [value: boolean];
  confirm: [];
}>();

const cancelBtnRef = ref<InstanceType<typeof AppButton> | null>(null);

function handleOpenAutoFocus(event: Event) {
  if (!props.danger) return;
  event.preventDefault();
  const el = cancelBtnRef.value?.$el as HTMLElement | undefined;
  const btn = el?.tagName === 'BUTTON' ? el : el?.querySelector('button');
  btn?.focus();
}
</script>

<template>
  <DialogRoot :open="open" @update:open="emit('update:open', $event)">
    <DialogPortal>
      <DialogOverlay class="fixed inset-0 z-50 bg-surface-0/75" />
      <DialogContent
        :class="
          cn(
            'fixed top-1/2 left-1/2 z-50 -translate-x-1/2 -translate-y-1/2 rounded-lg border border-edge-strong bg-surface-4 p-5 text-ink-primary focus:outline-none',
            size === 'sm' && 'w-[420px] max-w-[calc(100vw-32px)]',
            size === 'md' && 'w-[560px] max-w-[calc(100vw-32px)]',
            size === 'lg' && 'w-[780px] max-w-[calc(100vw-32px)]',
          )
        "
        @open-auto-focus="handleOpenAutoFocus"
      >
        <div class="flex items-start justify-between gap-3">
          <div class="min-w-0">
            <DialogTitle class="text-[16px] leading-[22px] font-bold text-ink-primary">
              {{ title }}
            </DialogTitle>
            <DialogDescription
              v-if="description"
              class="mt-1 text-[13px] leading-[20px] text-ink-secondary"
            >
              {{ description }}
            </DialogDescription>
          </div>
          <DialogClose as-child>
            <AppButton variant="icon" size="sm" tooltip="关闭对话框 (Esc)">
              <X class="h-4 w-4" />
            </AppButton>
          </DialogClose>
        </div>

        <div class="mt-4">
          <slot />
        </div>

        <div class="mt-5 flex items-center justify-end gap-2 border-t border-edge-subtle pt-3">
          <AppButton
            ref="cancelBtnRef"
            variant="secondary"
            @click="emit('update:open', false)"
          >
            {{ cancelLabel }}
          </AppButton>
          <AppButton
            :variant="danger ? 'danger' : 'primary'"
            :loading="loading"
            @click="emit('confirm')"
          >
            {{ confirmLabel }}
          </AppButton>
        </div>
      </DialogContent>
    </DialogPortal>
  </DialogRoot>
</template>
