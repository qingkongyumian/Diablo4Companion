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
    :title="slotLabel"
    :class="
      cn(
        'd4-slot-frame relative flex shrink-0 items-center justify-center overflow-hidden select-none transition-transform duration-120 ease-out',
        `d4-slot-frame--${rarity}`,
        size === 'sm' ? 'h-[60px] w-[36px]' : 'h-[82px] w-[50px]',
        selected && 'ring-2 ring-edge-gold-bright',
        $props.class,
      )
    "
  >
    <img
      v-if="imageSrc && !imageFailed"
      :src="imageSrc"
      :alt="slotLabel"
      class="h-full w-full object-contain p-1"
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

    <!-- 官方凹槽环居中垂直嵌合（1:1 暗黑4 C 面板 / 暗黑核） -->
    <div
      v-if="sockets > 0"
      class="pointer-events-none absolute inset-0 z-10 flex flex-col items-center justify-center gap-0.5"
    >
      <span
        v-for="idx in sockets"
        :key="idx"
        :class="
          cn(
            'd4-socket-ring flex items-center justify-center p-[3px]',
            size === 'sm'
              ? (sockets > 1 ? 'h-[16px] w-[16px]' : 'h-[19px] w-[19px]')
              : (sockets > 1 ? 'h-[23px] w-[23px]' : 'h-[27px] w-[27px]'),
          )
        "
      >
        <img
          v-if="socketIcons[idx - 1]"
          :src="socketIcons[idx - 1]"
          alt="孔位"
          class="h-full w-full object-contain"
        />
        <span
          v-else-if="idx <= filledSockets"
          class="h-1.5 w-1.5 rounded-full bg-ink-gold"
        />
      </span>
    </div>
  </div>
</template>
