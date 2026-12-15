<script setup lang="ts">
import { computed, ref } from 'vue';
import { Sparkles } from 'lucide-vue-next';
import {
  TooltipContent,
  TooltipPortal,
  TooltipRoot,
  TooltipTrigger,
} from 'reka-ui';
import type { CharmItemDto, CharmsSectionDto } from '@/api/types';
import { AppBadge } from '@/components/ui';
import { cn } from '@/lib/cn';

interface Props {
  charms: CharmsSectionDto;
}

const props = defineProps<Props>();

const failedIcons = ref<Record<string, boolean>>({});

const orbitOffsets = [
  { x: 142, y: 8 },
  { x: 272, y: 66 },
  { x: 272, y: 178 },
  { x: 142, y: 236 },
  { x: 12, y: 178 },
  { x: 12, y: 66 },
];

const positionedCharms = computed(() =>
  props.charms.items.slice(0, 6).map((item, idx) => ({
    item,
    pos: orbitOffsets[idx] ?? { x: 142, y: 122 },
  })),
);

function rarityBorderClass(item: CharmItemDto): string {
  switch (item.rarity) {
    case 'mythic':
      return 'border-rarity-mythic/70 bg-surface-2';
    case 'unique':
      return 'border-rarity-unique/70 bg-surface-2';
    case 'legendary':
      return 'border-rarity-legendary/60 bg-surface-2';
    case 'rare':
      return 'border-rarity-rare/55 bg-surface-2';
    default:
      return 'border-rarity-magic/55 bg-surface-2';
  }
}

function rarityTextClass(item: CharmItemDto): string {
  switch (item.rarity) {
    case 'mythic':
      return 'text-rarity-mythic';
    case 'unique':
      return 'text-rarity-unique';
    case 'legendary':
      return 'text-rarity-legendary';
    case 'rare':
      return 'text-rarity-rare';
    default:
      return 'text-rarity-magic';
  }
}
</script>

<template>
  <div class="space-y-3">
    <div
      v-if="!charms.seal && charms.items.length === 0"
      class="rounded-md border border-dashed border-edge-subtle bg-surface-2 px-4 py-6 text-center text-[12px] leading-[18px] text-ink-muted"
    >
      当前构筑方案未配置 S16 护身符星盘
    </div>

    <div v-else class="flex flex-col items-center gap-3 overflow-x-auto">
      <div class="relative h-[296px] w-[396px] shrink-0 select-none">
        <!-- 原版 S16 赫拉迪姆星盘祭坛暗金底图 -->
        <div class="d4-horadric-altar pointer-events-none absolute inset-0 opacity-45" />

        <!-- 六边形 SVG 星轨 -->
        <svg viewBox="0 0 396 296" class="pointer-events-none absolute inset-0 h-full w-full">
          <polygon
            points="198,34 328,92 328,204 198,262 68,204 68,92"
            fill="none"
            class="stroke-edge-gold/70"
            stroke-width="1.6"
          />
          <line
            v-for="(entry, idx) in positionedCharms"
            :key="idx"
            x1="198"
            y1="148"
            :x2="entry.pos.x + 56"
            :y2="entry.pos.y + 26"
            class="stroke-edge-gold/55"
            stroke-width="1.3"
          />
        </svg>

        <!-- 中央封印 -->
        <TooltipRoot v-if="charms.seal" :delay-duration="100">
          <TooltipTrigger as-child>
            <div
              class="d4-slot-frame d4-slot-frame--legendary absolute top-[117px] left-[167px] flex h-[62px] w-[62px] items-center justify-center rounded-full border-2 border-edge-gold-bright cursor-pointer"
            >
              <img
                v-if="charms.seal.iconUrl && !failedIcons[charms.seal.key]"
                :src="charms.seal.iconUrl"
                :alt="charms.seal.name"
                class="h-9 w-9 object-contain"
                @error="failedIcons[charms.seal.key] = true"
              />
              <Sparkles v-else class="h-5 w-5 text-ink-gold" />
            </div>
          </TooltipTrigger>
          <TooltipPortal>
            <TooltipContent
              side="top"
              :side-offset="8"
              class="z-50 p-3"
            >
              <article :class="cn('d4-tooltip-card w-[320px] max-w-full text-ink-primary', `d4-tooltip-card--${charms.seal.rarity}`)">
                <p class="text-[16px] leading-[22px] font-bold text-ink-gold">{{ charms.seal.name }}</p>
                <p class="text-[12px] leading-[17px] text-ink-secondary tabular-nums">
                  赫拉迪姆封印 · {{ charms.seal.qualityLabel }} · IP {{ charms.seal.itemPower }}
                </p>
                <div class="d4-ornate-divider">
                  <span class="d4-ornate-divider__left" />
                  <span class="d4-ornate-divider__right" />
                  <span class="d4-ornate-divider__center" />
                </div>
                <ul v-if="charms.seal.affixes.length > 0" class="space-y-1.5 text-[12px] leading-[18px] text-ink-primary">
                  <li v-for="(aff, i) in charms.seal.affixes" :key="i" class="flex items-start gap-2">
                    <span class="d4-bullet d4-bullet--diamond mt-[2px]" />
                    <span>{{ aff }}</span>
                  </li>
                </ul>
              </article>
            </TooltipContent>
          </TooltipPortal>
        </TooltipRoot>

        <!-- 6 个护身符环绕槽位 -->
        <TooltipRoot
          v-for="({ item, pos }, idx) in positionedCharms"
          :key="`${item.key}-${idx}`"
          :delay-duration="100"
        >
          <TooltipTrigger as-child>
            <div
              :style="{ left: `${pos.x}px`, top: `${pos.y}px` }"
              :class="
                cn(
                  'absolute flex h-[52px] w-[114px] items-center gap-2 rounded-sm border px-2 cursor-pointer transition-colors duration-120 hover:border-edge-gold-bright',
                  rarityBorderClass(item),
                )
              "
            >
              <div
                :class="
                  cn(
                    'd4-slot-frame flex h-9 w-7 shrink-0 items-center justify-center p-0.5',
                    `d4-slot-frame--${item.rarity}`,
                  )
                "
              >
                <img
                  v-if="item.iconUrl && !failedIcons[`${item.key}-${idx}`]"
                  :src="item.iconUrl"
                  :alt="item.name"
                  class="h-full w-full object-contain"
                  @error="failedIcons[`${item.key}-${idx}`] = true"
                />
                <Sparkles v-else class="h-4 w-4 text-ink-gold" />
              </div>
              <span
                :class="cn('min-w-0 flex-1 line-clamp-2 text-left text-[11px] leading-[14px] font-semibold', rarityTextClass(item))"
              >
                {{ item.name }}
              </span>
            </div>
          </TooltipTrigger>
          <TooltipPortal>
            <TooltipContent
              side="right"
              :side-offset="8"
              class="z-50 p-3"
            >
              <article :class="cn('d4-tooltip-card w-[320px] max-w-full text-ink-primary', `d4-tooltip-card--${item.rarity}`)">
                <p :class="cn('text-[16px] leading-[22px] font-bold', rarityTextClass(item))">
                  {{ item.name }}
                </p>
                <p class="text-[12px] leading-[17px] text-ink-secondary tabular-nums">
                  {{ item.qualityLabel }}护身符 · 物品强度 {{ item.itemPower }}
                </p>
                <div class="d4-ornate-divider">
                  <span class="d4-ornate-divider__left" />
                  <span class="d4-ornate-divider__right" />
                  <span class="d4-ornate-divider__center" />
                </div>
                <ul v-if="item.affixes.length > 0" class="space-y-1.5 text-[12px] leading-[18px] text-ink-primary">
                  <li v-for="(aff, i) in item.affixes" :key="i" class="flex items-start gap-2">
                    <span class="d4-bullet d4-bullet--legendary mt-[2px]" />
                    <span>{{ aff }}</span>
                  </li>
                </ul>
              </article>
            </TooltipContent>
          </TooltipPortal>
        </TooltipRoot>
      </div>

      <!-- 套装激活统计（显式拆解：神符 X 件 + 装备附加计数 +Y = 总计 Z 件） -->
      <div v-if="charms.sets.length > 0" class="w-full space-y-1.5">
        <div
          v-for="setInfo in charms.sets"
          :key="setInfo.setName"
          class="rounded-sm border border-edge-subtle bg-surface-2 px-2.5 py-2"
        >
          <div class="flex flex-wrap items-center justify-between gap-2">
            <span class="text-[12px] leading-[18px] font-semibold text-ink-primary">
              {{ setInfo.setName }}
            </span>
            <div class="flex items-center gap-1.5 tabular-nums">
              <span v-if="setInfo.gearBonusCount" class="text-[11px] leading-[15px] text-ink-bronze">
                神符 {{ setInfo.charmCount ?? setInfo.equippedCount }} 件 · 装备附加计数 +{{ setInfo.gearBonusCount }}
              </span>
              <AppBadge tone="gold" size="sm">总计 {{ setInfo.equippedCount }} 件</AppBadge>
            </div>
          </div>
          <div v-if="setInfo.bonuses.length > 0" class="mt-1 space-y-0.5">
            <p
              v-for="(bonus, bi) in setInfo.bonuses"
              :key="bi"
              :class="
                cn(
                  'text-[11px] leading-[15px]',
                  bonus.active ? 'text-status-success font-medium' : 'text-ink-muted',
                )
              "
            >
              [{{ bonus.required }}件] {{ bonus.description }}
            </p>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>
