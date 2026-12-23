<script setup lang="ts">
import { ref } from 'vue';
import { AppDrawer } from '@/components/ui';
import { TooltipContent, TooltipPortal, TooltipRoot, TooltipTrigger } from 'reka-ui';

defineProps<{
  name: string;
  subtitle?: string;
  iconUrl?: string;
  side?: 'top' | 'right' | 'bottom' | 'left';
  disabled?: boolean;
}>();

const pinned = ref(false);
</script>

<template>
  <TooltipRoot :delay-duration="120" :disabled="disabled || pinned">
    <TooltipTrigger as-child><slot :pin="() => pinned = true" /></TooltipTrigger>
    <TooltipPortal>
      <TooltipContent
        :side="side ?? 'right'"
        :side-offset="8"
        :collision-padding="8"
        prioritize-position
        sticky="always"
        class="z-50 max-h-[min(var(--reka-tooltip-content-available-height),calc(100dvh-16px))] overflow-y-auto overscroll-contain rounded-md"
      >
        <article class="d4-tooltip-card d4-tooltip-card--legendary w-[352px] max-w-[calc(100vw-16px)] space-y-3 p-4 text-[13px] leading-5 text-ink-primary">
          <header class="flex items-center gap-3">
            <img
              v-if="iconUrl" :key="iconUrl" :src="iconUrl" alt="" class="h-11 w-11 object-contain"
              @error="($event.target as HTMLImageElement).hidden = true"
            />
            <div class="min-w-0">
              <h3 class="break-words text-[16px] font-semibold text-ink-gold">{{ name }}</h3>
              <p v-if="subtitle" class="text-[12px] text-ink-secondary">{{ subtitle }}</p>
            </div>
          </header>
          <div class="space-y-2 border-t border-edge-subtle pt-2"><slot name="details" /></div>
        </article>
      </TooltipContent>
    </TooltipPortal>
  </TooltipRoot>
  <AppDrawer v-if="pinned" v-model:open="pinned" :title="name">
    <p v-if="subtitle" class="mb-3 text-ink-secondary">{{ subtitle }}</p>
    <div class="space-y-2"><slot name="details" /></div>
  </AppDrawer>
</template>
