<script setup lang="ts">
import { ref } from 'vue';
import { getStaticIconUrl } from '@/lib/staticAssets';

interface Props {
  ritualName: string;
  ritualTrigger: string;
  ritualIconUrl?: string;
  invocationName: string;
  invocationEffect: string;
  invocationIconUrl?: string;
}

defineProps<Props>();

const ritualFailed = ref(false);
const invocationFailed = ref(false);
</script>

<template>
  <div class="flex items-center gap-2 rounded-md border border-edge-subtle bg-surface-2 px-3 py-2.5">
    <div class="flex min-w-0 flex-1 items-center gap-2.5 rounded-sm border border-edge-gold bg-surface-1 px-2.5 py-1.5">
      <div class="d4-socket-ring flex h-9 w-9 shrink-0 items-center justify-center p-1">
        <img
          v-if="!ritualFailed"
          :src="ritualIconUrl || getStaticIconUrl('rune_condition.png')"
          :alt="ritualName"
          class="h-full w-full object-contain"
          @error="ritualFailed = true"
        />
      </div>
      <div class="min-w-0 flex-1">
        <div class="flex items-center justify-between gap-2">
          <span class="truncate text-[13px] leading-[20px] font-semibold text-ink-gold">{{ ritualName }}</span>
          <span class="shrink-0 text-[11px] leading-[15px] font-semibold text-ink-bronze">仪式</span>
        </div>
        <p class="truncate text-[12px] leading-[18px] text-ink-secondary" :title="ritualTrigger">{{ ritualTrigger }}</p>
      </div>
    </div>

    <div class="flex shrink-0 items-center gap-0.5">
      <span class="h-[2px] w-2.5 bg-edge-gold-bright" />
      <span class="d4-rune-chain h-6 w-4 shrink-0" />
      <span class="h-[2px] w-2.5 bg-rarity-mythic" />
    </div>

    <div class="flex min-w-0 flex-1 items-center gap-2.5 rounded-sm border border-rarity-mythic/70 bg-surface-1 px-2.5 py-1.5">
      <div class="d4-socket-ring flex h-9 w-9 shrink-0 items-center justify-center p-1">
        <img
          v-if="!invocationFailed"
          :src="invocationIconUrl || getStaticIconUrl('rune_effect.png')"
          :alt="invocationName"
          class="h-full w-full object-contain"
          @error="invocationFailed = true"
        />
      </div>
      <div class="min-w-0 flex-1">
        <div class="flex items-center justify-between gap-2">
          <span class="truncate text-[13px] leading-[20px] font-semibold text-rarity-mythic">
            {{ invocationName }}
          </span>
          <span class="shrink-0 text-[11px] leading-[15px] font-semibold text-rarity-mythic">祈愿</span>
        </div>
        <p class="truncate text-[12px] leading-[18px] text-ink-secondary" :title="invocationEffect">{{ invocationEffect }}</p>
      </div>
    </div>
  </div>
</template>
