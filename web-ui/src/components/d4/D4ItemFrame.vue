<script setup lang="ts">
import { ref, watch } from 'vue';
import { Shield } from 'lucide-vue-next';
import { cn } from '@/lib/cn';

export type ItemRarity =
  | 'common'
  | 'magic'
  | 'rare'
  | 'legendary'
  | 'unique'
  | 'mythic';

export type LiveMatchState = 'none' | 'matched' | 'partial' | 'missing';

interface Props {
  rarity?: ItemRarity;
  size?: 'sm' | 'md';
  imageSrc?: string;
  fallbackIconSrc?: string;
  slotLabel?: string;
  sockets?: number;
  filledSockets?: number;
  socketIcons?: string[];
  greaterCount?: number;
  liveState?: LiveMatchState;
  selected?: boolean;
  class?: string;
}

const props = withDefaults(defineProps<Props>(), {
  rarity: 'legendary',
  size: 'md',
  imageSrc: undefined,
  fallbackIconSrc: undefined,
  slotLabel: '装备',
  sockets: 0,
  filledSockets: 0,
  socketIcons: () => [],
  greaterCount: 0,
  liveState: 'none',
  selected: false,
  class: undefined,
});

const imageFailed = ref(false);
const failedSockets = ref<string[]>([]);
const fallbackFailed = ref(false);

watch(
  () => [props.imageSrc, props.fallbackIconSrc],
  () => {
    imageFailed.value = false;
    fallbackFailed.value = false;
  },
);
</script>

<template>
  <div
    :class="
      cn(
        'group/frame d4-slot-frame relative flex shrink-0 items-center justify-center overflow-hidden select-none transition-transform duration-120 ease-out',
        `d4-slot-frame--${rarity}`,
        size === 'sm' ? 'h-[60px] w-[36px]' : 'h-[80px] w-[48px]',
        selected && 'ring-2 ring-edge-gold-bright',
        $props.class,
      )
    "
  >
    <img
      v-if="imageSrc && !imageFailed"
      :src="imageSrc"
      :alt="slotLabel"
      class="h-full w-full object-contain"
      @error="imageFailed = true"
    />

    <img
      v-else-if="fallbackIconSrc && !fallbackFailed"
      :src="fallbackIconSrc"
      :alt="slotLabel"
      class="h-7 w-7 object-contain opacity-90"
      @error="fallbackFailed = true"
    />

    <div v-else class="flex flex-col items-center justify-center gap-0.5 text-ink-muted">
      <Shield class="h-4 w-4 opacity-70" />
      <span class="max-w-full truncate px-0.5 text-[11px] leading-[15px]">
        {{ slotLabel.slice(0, 2) }}
      </span>
    </div>

    <span
      v-if="liveState !== 'none'"
      :class="
        cn(
          'absolute top-1 right-1 h-2 w-2 rounded-full border border-surface-0',
          liveState === 'matched' && 'bg-status-success',
          liveState === 'partial' && 'bg-status-warning',
          liveState === 'missing' && 'bg-status-danger',
        )
      "
    />

    <div
      v-if="sockets > 0"
      class="pointer-events-none absolute inset-0 flex flex-col items-center justify-center opacity-55 group-hover/frame:opacity-100 transition-opacity duration-120 group-hover/gear:opacity-100 group-focus-visible/gear:opacity-100"
    >
      <span
        v-for="idx in sockets"
        :key="idx"
        class="d4-socket-ring flex aspect-square w-[62.5%] items-center justify-center"
      >
        <img
          v-if="socketIcons[idx - 1] && !failedSockets.includes(socketIcons[idx - 1]!)"
          :src="socketIcons[idx - 1]"
          alt=""
          class="h-full w-full object-contain"
          @error="failedSockets.push(socketIcons[idx - 1]!)"
        />
        <span
          v-else-if="idx <= filledSockets"
          class="h-1.5 w-1.5 rounded-full bg-ink-gold"
        />
      </span>
    </div>
  </div>
</template>
