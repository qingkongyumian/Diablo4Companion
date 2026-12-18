<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import type { StudioSocketDto } from '@/api/types';
import { cn } from '@/lib/cn';
import { getStaticIconUrl } from '@/lib/staticAssets';
import D4AffixRow from './D4AffixRow.vue';
import { type ItemRarity } from './D4ItemFrame.vue';

export interface TooltipAffixItem {
  label: string;
  value?: string | null;
  greater?: boolean;
  tempered?: boolean;
  masterworkTier?: 0 | 1 | 2 | 3;
  matched?: boolean;
  missing?: boolean;
}

interface Props {
  name: string;
  slotName: string;
  rarity?: ItemRarity;
  itemPower?: number;
  quality?: number;
  flavorText?: string;
  baseStatText?: string;
  dropSource?: string;
  imageSrc?: string;
  fallbackIconSrc?: string;
  sockets?: StudioSocketDto[];
  greaterCount?: number;
  affixes: TooltipAffixItem[];
  aspectName?: string;
  aspectDescription?: string;
  aspectIconUrl?: string;
  transfiguredText?: string;
  horadricText?: string;
  liveGapText?: string;
  class?: string;
}

const props = withDefaults(defineProps<Props>(), {
  rarity: 'legendary',
  itemPower: 800,
  quality: 0,
  flavorText: undefined,
  baseStatText: undefined,
  dropSource: undefined,
  imageSrc: undefined,
  fallbackIconSrc: undefined,
  sockets: () => [],
  greaterCount: 0,
  aspectName: undefined,
  aspectDescription: undefined,
  aspectIconUrl: undefined,
  transfiguredText: undefined,
  horadricText: undefined,
  liveGapText: undefined,
  class: undefined,
});

const itemImgFailed = ref(false);
const fallbackImgFailed = ref(false);

watch(
  () => [props.imageSrc, props.fallbackIconSrc],
  () => {
    itemImgFailed.value = false;
    fallbackImgFailed.value = false;
  },
);

const titleColorClass = computed(() => {
  switch (props.rarity) {
    case 'common':
      return 'text-rarity-common';
    case 'magic':
      return 'text-rarity-magic';
    case 'rare':
      return 'text-rarity-rare';
    case 'legendary':
      return 'text-rarity-legendary';
    case 'unique':
      return 'text-rarity-unique';
    case 'mythic':
      return 'text-d4-transfigured';
    default:
      return 'text-ink-primary';
  }
});

const rarityTierText = computed(() => {
  const prefix = props.itemPower >= 780 ? '先祖' : '';
  const cleanSlot = props.slotName
    .split('·')[0]
    ?.replace(/\s*\d+\s*$/, '')
    .trim() ?? '';
  switch (props.rarity) {
    case 'mythic':
      return `${prefix}神话暗金${cleanSlot}`;
    case 'unique':
      return `${prefix}暗金${cleanSlot}`;
    case 'legendary':
      return `${prefix}传奇${cleanSlot}`;
    case 'rare':
      return `稀有${cleanSlot}`;
    case 'magic':
      return `魔法${cleanSlot}`;
    default:
      return `普通${cleanSlot}`;
  }
});

const starCount = computed(() => Math.min(4, Math.max(0, props.greaterCount)));

const horadricParts = computed(() => {
  const text = props.horadricText ?? '';
  const idx = text.indexOf('的套装计数');
  if (idx > 0) {
    return {
      setName: text.slice(0, idx),
      rest: text.slice(idx),
    };
  }
  return {
    setName: '',
    rest: text,
  };
});

const resolvedItemArt = computed(() => {
  if (props.imageSrc && !itemImgFailed.value) return props.imageSrc;
  if (props.fallbackIconSrc && !fallbackImgFailed.value) return props.fallbackIconSrc;
  return '';
});

function handleArtError() {
  if (props.imageSrc && !itemImgFailed.value) {
    itemImgFailed.value = true;
  } else {
    fallbackImgFailed.value = true;
  }
}
</script>

<template>
  <article
    :class="
      cn(
        'd4-tooltip-card d4-item-card w-[400px] max-w-full text-ink-primary',
        `d4-tooltip-card--${rarity}`,
        $props.class,
      )
    "
  >
    <!-- 头部：左侧名称+太古星+先祖品质+物品强度+品质；右侧悬浮原版3D装备 -->
    <header class="flex items-start justify-between gap-3">
      <div class="min-w-0 flex-1 space-y-0.5">
        <div class="flex flex-wrap items-center gap-1.5">
          <h3 :class="cn('font-display text-[19px] leading-[26px] font-bold', titleColorClass)">
            {{ name }}
          </h3>
          <span
            v-if="starCount > 0"
            class="inline-flex items-center gap-0.5"
            aria-label="太古属性"
          >
            <span
              v-for="n in starCount"
              :key="n"
              class="d4-ga-star h-4 w-4"
            />
          </span>
        </div>

        <p :class="cn('text-[15px] leading-[22px] font-medium', titleColorClass)">
          {{ rarityTierText }}
        </p>
        <p v-if="itemPower > 0" class="text-[15px] leading-[22px] text-ink-secondary tabular-nums">
          {{ itemPower }} 物品强度
        </p>
        <p
          v-if="quality > 0"
          class="text-[15px] leading-[22px] font-medium text-rarity-magic tabular-nums"
        >
          {{ quality }} 品质
        </p>
      </div>

      <img
        v-if="resolvedItemArt"
        :src="resolvedItemArt"
        :alt="name"
        class="-mt-2 -mr-1 h-[90px] w-[84px] shrink-0 object-contain"
        @error="handleArtError"
      />
    </header>

    <!-- 原版三棱菱形分割线 -->
    <div class="d4-ornate-divider">
      <span class="d4-ornate-divider__left" />
      <span class="d4-ornate-divider__right" />
      <span class="d4-ornate-divider__center" />
    </div>

    <!-- 基础护甲区（如有） -->
    <template v-if="baseStatText">
      <p class="py-0.5 text-[15px] leading-[22px] font-semibold text-ink-primary tabular-nums">
        {{ baseStatText }}
      </p>
      <div class="d4-ornate-divider">
        <span class="d4-ornate-divider__left" />
        <span class="d4-ornate-divider__right" />
        <span class="d4-ornate-divider__center" />
      </div>
    </template>

    <!-- 词缀区（基础 / 太古 / 回火 / 精造） -->
    <div v-if="affixes.length > 0" class="d4-item-affixes space-y-0.5">
      <D4AffixRow
        v-for="(affix, idx) in affixes"
        :key="idx"
        v-bind="affix"
        variant="tooltip"
        wrap
        class="px-0 py-0.5 text-[15px]"
      />
    </div>

    <!-- S16 赫拉迪姆套装计数 / 词条 -->
    <div
      v-if="horadricText"
      class="mt-2.5 flex items-start gap-2 text-[15px] leading-[23px]"
    >
      <span class="d4-bullet d4-bullet--legendary mt-[2px] text-[15px]" />
      <p class="font-medium text-rarity-legendary">
        <span v-if="horadricParts.setName" class="font-semibold text-status-success">
          {{ horadricParts.setName }}
        </span>
        <span>{{ horadricParts.rest }}</span>
      </p>
    </div>

    <!-- 威能 / 暗金特效正文 -->
    <div
      v-if="aspectDescription || (aspectName && aspectName !== name)"
      class="mt-2 flex items-start gap-2 text-[15px] leading-[23px]"
    >
      <span class="d4-bullet d4-bullet--legendary mt-[2px] text-[15px]" />
      <div class="space-y-0.5">
        <p
          v-if="aspectName && aspectName !== name"
          class="font-semibold text-rarity-legendary"
        >
          {{ aspectName }}
        </p>
        <p
          v-if="aspectDescription"
          :class="cn('whitespace-pre-line', titleColorClass)"
        >
          <span v-if="rarity === 'mythic' && aspectDescription.includes(' - ')" class="text-[12px] text-ink-secondary">基础范围 · </span>
          <template v-for="(part, i) in aspectDescription.split(/(\[[^\]]+\]%?|\d+(?:\.\d+)?%?)/)" :key="i">
            <span :class="i % 2 ? 'whitespace-nowrap text-ink-gold tabular-nums' : undefined">{{ part }}</span>
          </template>
        </p>
      </div>
    </div>

    <!-- S16 赫拉迪姆魔盒转幻威能 -->
    <div
      v-if="transfiguredText"
      class="mt-2 flex items-start gap-2 text-[15px] leading-[22px] text-d4-transfigured"
    >
      <span class="d4-bullet d4-bullet--cube mt-[2px] text-[15px]" />
      <span>{{ transfiguredText }}</span>
    </div>

    <!-- 宝石 / 符文凹槽列表（官方凹槽环 + 双行名称与效果） -->
    <div
      v-if="sockets.length > 0"
      class="d4-item-sockets mt-3 space-y-2 border-t border-edge-subtle/70 pt-2.5"
    >
      <div
        v-for="(sock, si) in sockets"
        :key="si"
        class="flex items-center gap-2.5"
      >
        <div class="d4-socket-ring flex h-8 w-8 shrink-0 items-center justify-center p-1">
          <img
            :src="sock.iconUrl || getStaticIconUrl(sock.type === 'rune' ? 'rune_icon.png' : 'aspect_drop.png')"
            :alt="sock.name"
            class="h-full w-full object-contain"
          />
        </div>
        <div class="min-w-0 flex-1 text-[15px] leading-[22px]">
          <p class="truncate font-semibold text-ink-primary">{{ sock.name }}</p>
          <p v-if="sock.effect" class="text-ink-secondary">{{ sock.effect }}</p>
        </div>
      </div>
    </div>

    <p v-if="flavorText" class="mt-2 font-display text-[12px] leading-[18px] text-ink-secondary italic">
      {{ flavorText }}
    </p>

    <!-- 底部掉落出处 -->
    <div
      v-if="dropSource"
      class="mt-3 border-t border-edge-subtle/70 pt-2 text-[12px] leading-[18px]"
    >
      <span class="text-ink-muted">掉落出处：</span>
      <span class="font-medium text-status-info">{{ dropSource }}</span>
    </div>

    <!-- 实机对比诊断脚标 -->
    <footer
      v-if="liveGapText"
      class="mt-2.5 flex items-center justify-between gap-2 border-t border-edge-subtle/70 pt-2 text-[11px] leading-[16px] tabular-nums"
    >
      <span class="shrink-0 text-ink-muted">实机对比</span>
      <span class="text-right font-medium text-ink-gold">{{ liveGapText }}</span>
    </footer>
  </article>
</template>
