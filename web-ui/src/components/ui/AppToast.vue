<script setup lang="ts">
import { AlertTriangle, CheckCircle2, Info, X } from 'lucide-vue-next';
import { useToast } from '@/composables/useToast';

const { toasts, dismiss } = useToast();
</script>

<template>
  <Teleport to="body">
    <div
      aria-live="polite"
      class="pointer-events-none fixed right-4 bottom-4 z-50 flex w-[320px] max-w-[calc(100vw-32px)] flex-col gap-2"
    >
      <div
        v-for="item in toasts"
        :key="item.id"
        class="pointer-events-auto flex items-center gap-2.5 rounded-md border border-edge-strong bg-surface-4 px-3 py-2.5 text-[13px] leading-[20px] text-ink-primary"
      >
        <CheckCircle2
          v-if="item.tone === 'success'"
          class="h-4 w-4 shrink-0 text-status-success"
        />
        <AlertTriangle
          v-else-if="item.tone === 'warning'"
          class="h-4 w-4 shrink-0 text-status-warning"
        />
        <Info v-else class="h-4 w-4 shrink-0 text-status-info" />

        <span class="min-w-0 flex-1">{{ item.message }}</span>

        <button
          type="button"
          aria-label="关闭通知"
          class="inline-flex h-5 w-5 shrink-0 items-center justify-center rounded-sm text-ink-muted hover:bg-surface-3 hover:text-ink-primary cursor-pointer"
          @click="dismiss(item.id)"
        >
          <X class="h-3.5 w-3.5" />
        </button>
      </div>
    </div>
  </Teleport>
</template>
