<script setup lang="ts">
import { computed, ref } from 'vue';
import { Check, ChevronRight, Compass, GitCompare, Radio, RotateCw } from 'lucide-vue-next';
import {
  TooltipContent,
  TooltipPortal,
  TooltipRoot,
  TooltipTrigger,
} from 'reka-ui';
import type {
  SlotDiagnosticDto,
  SnapshotDiagnosticsPayload,
  StudioContextDto,
  StudioSlotDto,
} from '@/api/types';
import {
  D4CharmOrbit,
  D4ItemFrame,
  D4ItemTooltip,
  D4RunePair,
  D4SkillBar,
} from '@/components/d4';
import { AppBadge, AppButton, AppCard, AppEmptyState } from '@/components/ui';
import { cn } from '@/lib/cn';
import { getClassIconUrl, getSlotIconUrl, getStaticIconUrl, getWebsiteIconUrl } from '@/lib/staticAssets';

interface Props {
  context: StudioContextDto;
  diagnostics?: SnapshotDiagnosticsPayload | null;
  isCapturing?: boolean;
  sourceSite?: string;
  switchingVariant?: boolean;
}

const props = withDefaults(defineProps<Props>(), {
  diagnostics: null,
  isCapturing: false,
  sourceSite: 'D2Core',
  switchingVariant: false,
});

const emit = defineEmits<{
  selectSlot: [slotKey: string];
  jumpParagon: [boardKey: string];
  switchVariant: [variantName: string];
  toggleCapture: [];
  openCompare: [];
}>();

const portraitFailed = ref(false);
const glyphIconFailed = ref<Record<string, boolean>>({});
const expertiseImgFailed = ref<Record<string, boolean>>({});
const paperdollMode = ref<'target' | 'live'>('target');

const diagMap = computed(() => {
  const map = new Map<string, SlotDiagnosticDto>();
  for (const s of props.diagnostics?.report?.slots ?? []) {
    map.set(s.slotKey.toLowerCase(), s);
  }
  return map;
});

function mapLiveRarity(raw: string, isUnique: boolean): StudioSlotDto['rarity'] {
  const r = raw.toLowerCase();
  if (r.includes('mythic')) return 'mythic';
  if (isUnique || r.includes('unique')) return 'unique';
  if (r.includes('rare')) return 'rare';
  if (r.includes('magic')) return 'magic';
  return 'legendary';
}

function projectDisplaySlot(targetSlot: StudioSlotDto): StudioSlotDto {
  if (paperdollMode.value === 'target') {
    return targetSlot;
  }

  const diag = diagMap.value.get(targetSlot.slotKey.toLowerCase());
  const eq = diag?.equippedItem ?? null;
  if (!eq) {
    return {
      ...targetSlot,
      rarity: 'common',
      itemName: '未从游戏提取',
      itemPower: 0,
      quality: 0,
      baseStatText: '',
      dropSource: '',
      iconUrl: targetSlot.slotIconUrl || getSlotIconUrl(targetSlot.slotKey),
      sockets: [],
      affixes: [],
      aspectName: '',
      aspectDescription: '请点击顶部「录制我的装备」并在暗黑4中悬停该部位装备。',
      horadricText: '',
      transfiguredText: '',
      liveState: 'missing',
      liveGapText: diag?.recommendedAction || '尚未录入游戏实机装备',
      hasEquipped: false,
    };
  }

  return {
    ...targetSlot,
    rarity: mapLiveRarity(eq.itemRarity, eq.isUnique),
    itemName: eq.aspectOrUniqueName || targetSlot.slotDisplayName,
    itemType: eq.itemType || targetSlot.itemType,
    itemPower: eq.itemPower || 0,
    quality: 0,
    sockets: [],
    affixes: eq.affixes.map((a) => ({
      label: a.rawText || a.displayName,
      value: a.value ? String(a.value) : null,
      greater: a.isGreater,
      tempered: a.isTempered,
      masterworkTier: 0,
      matched: diag?.matchedAffixNames.some((m) => m === a.displayName) ?? false,
      missing: false,
    })),
    aspectName: eq.aspectOrUniqueName,
    aspectDescription: diag?.recommendedAction || '已录制实机装备属性',
    transfiguredText: '',
    horadricText: '',
    dropSource: '',
    hasEquipped: true,
  };
}

const displaySlots = computed(() => props.context.slots.map(projectDisplaySlot));
const leftSlots = computed(() => displaySlots.value.filter((s) => s.side === 'left'));
const rightSlots = computed(() => displaySlots.value.filter((s) => s.side === 'right'));

function countFilledSockets(slot: StudioSlotDto): number {
  return slot.sockets.length;
}

function greaterAffixCount(slot: StudioSlotDto): number {
  return Math.min(4, slot.affixes.filter((a) => a.greater).length);
}

function socketIconsList(slot: StudioSlotDto): string[] {
  return slot.sockets.map(
    (s) => s.iconUrl || getStaticIconUrl(s.type === 'rune' ? 'rune_icon.png' : 'aspect_drop.png'),
  );
}

function slotRarityTitleClass(rarity: string): string {
  switch (rarity) {
    case 'mythic':
      return 'text-rarity-mythic';
    case 'unique':
      return 'text-rarity-unique';
    case 'legendary':
      return 'text-rarity-legendary';
    case 'rare':
      return 'text-rarity-rare';
    case 'common':
      return 'text-ink-muted';
    default:
      return 'text-ink-primary';
  }
}
</script>

<template>
  <div class="space-y-4">
    <!-- 顶部全宽阶段变体药丸条 -->
    <div
      v-if="context.variants.length > 0"
      class="flex flex-wrap items-center gap-2 rounded-md border border-edge-subtle bg-surface-1 px-3 py-2"
    >
      <span class="mr-1 text-[12px] leading-[18px] font-semibold text-ink-bronze">
        目标 BD 阶段 ({{ context.variants.length }})
      </span>
      <button
        v-for="v in context.variants"
        :key="v.name"
        type="button"
        :disabled="switchingVariant"
        :class="
          cn(
            'inline-flex items-center gap-1.5 rounded-sm border px-2.5 py-1 text-[12px] leading-[18px] transition-colors duration-120 cursor-pointer',
            v.isSelected
              ? 'border-edge-gold-bright bg-brand-gold-soft font-semibold text-ink-gold'
              : 'border-edge-subtle bg-surface-2 text-ink-secondary hover:border-edge-gold hover:bg-surface-3 hover:text-ink-primary',
          )
        "
        @click="emit('switchVariant', v.name)"
      >
        <Check v-if="v.isSelected" class="h-3.5 w-3.5 shrink-0 text-status-success" />
        <span>{{ v.name }}</span>
        <span class="text-[11px] leading-[15px] text-ink-muted tabular-nums">
          · {{ v.gearCount }}件/{{ v.paragonCount }}盘
        </span>
      </button>
    </div>

    <!-- 经典双栏骨架：左栏（配装纸娃娃 + 主动技能栏）；右栏（S16 护身符星盘 + 符文之语 + 巅峰序列） -->
    <div class="grid grid-cols-1 items-start gap-4 lg:grid-cols-[minmax(480px,1.12fr)_minmax(380px,0.9fr)]">
      <!-- 左栏 -->
      <div class="space-y-4">
        <AppCard variant="panel" padding="sm" class="relative flex flex-col gap-2 overflow-hidden">
          <header class="mb-1 flex flex-wrap items-center justify-between gap-2">
            <div class="flex items-center gap-2">
              <img
                :src="context.classIconUrl || getClassIconUrl(context.classShortCode || context.classKey)"
                :alt="context.className"
                class="h-5 w-5 shrink-0 object-contain"
              />
              <h2 class="text-[14px] leading-[20px] font-semibold text-ink-gold">
                {{ paperdollMode === 'target' ? '目标 BD 配装纸娃娃' : '我的实机配装纸娃娃（游戏内提取）' }}
              </h2>
              <AppBadge tone="neutral" size="sm">{{ context.className }}</AppBadge>
            </div>

            <!-- 目标 BD vs 我的实机 二态切换 -->
            <div class="flex items-center gap-1 rounded-sm border border-edge-subtle bg-surface-2 p-0.5">
              <button
                type="button"
                :class="
                  cn(
                    'inline-flex items-center gap-1 rounded-sm px-2 py-0.5 text-[11px] leading-[16px] font-medium transition-colors duration-120 cursor-pointer',
                    paperdollMode === 'target'
                      ? 'bg-brand-gold-soft text-ink-gold border border-edge-gold/70'
                      : 'text-ink-secondary hover:text-ink-primary border border-transparent',
                  )
                "
                @click="paperdollMode = 'target'"
              >
                <img
                  :src="getWebsiteIconUrl(sourceSite)"
                  :alt="sourceSite"
                  class="h-3.5 w-3.5 shrink-0 object-contain"
                />
                <span>目标 BD 配装</span>
              </button>
              <button
                type="button"
                :class="
                  cn(
                    'inline-flex items-center gap-1 rounded-sm px-2 py-0.5 text-[11px] leading-[16px] font-medium transition-colors duration-120 cursor-pointer tabular-nums',
                    paperdollMode === 'live'
                      ? 'bg-brand-gold-soft text-ink-gold border border-edge-gold/70'
                      : 'text-ink-secondary hover:text-ink-primary border border-transparent',
                  )
                "
                @click="paperdollMode = 'live'"
              >
                <span>我的实机配装 ({{ context.capturedSlotCount }}/{{ context.activeSlotCount }})</span>
              </button>
            </div>
          </header>

          <div class="relative flex min-h-[436px] items-center justify-between gap-2 rounded-md border border-edge-gold/50 bg-surface-0 px-3 py-3 overflow-hidden">
            <!-- 背景职业立绘 -->
            <template v-if="context.paperdollUrl && !portraitFailed">
              <img
                :src="context.paperdollUrl"
                :alt="context.className"
                class="pointer-events-none absolute inset-0 m-auto h-full w-auto max-w-[78%] object-cover object-top opacity-85"
                @error="portraitFailed = true"
              />
              <div class="pointer-events-none absolute inset-0 bg-gradient-to-r from-surface-0 via-surface-0/25 to-surface-0" />
              <div class="pointer-events-none absolute inset-0 bg-gradient-to-b from-surface-0/65 via-transparent to-surface-0/85" />
            </template>
            <div
              v-else
              class="pointer-events-none absolute inset-0 flex flex-col items-center justify-center gap-2 opacity-35"
            >
              <img
                :src="context.classIconUrl || getClassIconUrl(context.classShortCode || context.classKey)"
                :alt="context.className"
                class="h-28 w-28 object-contain"
              />
              <span class="font-display text-[16px] leading-[22px] text-ink-bronze">
                {{ context.className }}
              </span>
            </div>

            <!-- 左侧防具纵列 -->
            <div class="relative z-10 flex flex-col gap-2.5">
              <TooltipRoot
                v-for="slot in leftSlots"
                :key="slot.slotKey"
                :delay-duration="120"
              >
                <TooltipTrigger as-child>
                  <button
                    type="button"
                    :data-slot-key="slot.slotKey"
                    :class="
                      cn(
                        'flex items-center gap-2.5 rounded-sm px-1.5 py-0.5 text-left transition-colors duration-120 hover:bg-surface-3/75 cursor-pointer',
                        paperdollMode === 'live' && !slot.hasEquipped && 'opacity-70',
                      )
                    "
                    @click="emit('selectSlot', slot.slotKey)"
                  >
                    <D4ItemFrame
                      :rarity="slot.rarity"
                      :image-src="slot.iconUrl"
                      :fallback-icon-src="slot.slotIconUrl || getSlotIconUrl(slot.slotKey)"
                      :slot-label="slot.slotDisplayName"
                      :sockets="slot.sockets.length"
                      :filled-sockets="countFilledSockets(slot)"
                      :socket-icons="socketIconsList(slot)"
                      :live-state="slot.liveState"
                    />
                    <div class="hidden min-w-0 max-w-[144px] sm:block">
                      <div class="flex items-center gap-1">
                        <p :class="cn('truncate text-[13px] leading-[18px] font-semibold', slotRarityTitleClass(slot.rarity))">
                          {{ slot.itemName }}
                        </p>
                        <span v-if="greaterAffixCount(slot) > 0" class="inline-flex shrink-0 items-center gap-0.5">
                          <span
                            v-for="n in greaterAffixCount(slot)"
                            :key="n"
                            class="d4-ga-star h-3.5 w-3.5"
                          />
                        </span>
                      </div>
                      <p class="truncate text-[11px] leading-[15px] text-ink-secondary tabular-nums">
                        {{ slot.slotDisplayName }} · {{ slot.itemPower > 0 ? `IP ${slot.itemPower}` : '未录入' }}
                      </p>
                      <p v-if="slot.horadricText" class="truncate text-[11px] leading-[15px] text-ink-gold">
                        ✦ {{ slot.horadricText }}
                      </p>
                    </div>
                  </button>
                </TooltipTrigger>
                <TooltipPortal>
                  <TooltipContent side="right" :side-offset="12" class="z-50 max-h-[calc(100dvh-8px)] overflow-y-auto p-3" :collision-padding="4">
                    <D4ItemTooltip
                      :name="slot.itemName"
                      :slot-name="`${slot.slotDisplayName} · ${slot.itemType}`"
                      :rarity="slot.rarity"
                      :item-power="slot.itemPower || 800"
                      :quality="slot.quality"
                      :base-stat-text="slot.baseStatText"
                      :drop-source="slot.dropSource"
                      :image-src="slot.iconUrl"
                      :fallback-icon-src="slot.slotIconUrl || getSlotIconUrl(slot.slotKey)"
                      :sockets="slot.sockets"
                      :greater-count="greaterAffixCount(slot)"
                      :affixes="slot.affixes"
                      :aspect-name="slot.aspectName"
                      :aspect-description="slot.aspectDescription"
                      :aspect-icon-url="slot.aspectIconUrl"
                      :transfigured-text="slot.transfiguredText || undefined"
                      :horadric-text="slot.horadricText || undefined"
                      :flavor-text="slot.flavorText"
                      :live-gap-text="slot.liveState === 'none' ? undefined : slot.liveGapText"
                    />
                  </TooltipContent>
                </TooltipPortal>
              </TooltipRoot>
            </div>

            <!-- 右侧饰品与武器纵列 -->
            <div class="relative z-10 flex flex-col items-end gap-2.5">
              <TooltipRoot
                v-for="slot in rightSlots"
                :key="slot.slotKey"
                :delay-duration="120"
              >
                <TooltipTrigger as-child>
                  <button
                    type="button"
                    :data-slot-key="slot.slotKey"
                    :class="
                      cn(
                        'flex items-center gap-2.5 rounded-sm px-1.5 py-0.5 text-right transition-colors duration-120 hover:bg-surface-3/75 cursor-pointer',
                        paperdollMode === 'live' && !slot.hasEquipped && 'opacity-70',
                      )
                    "
                    @click="emit('selectSlot', slot.slotKey)"
                  >
                    <div class="hidden min-w-0 max-w-[144px] sm:block">
                      <div class="flex items-center justify-end gap-1">
                        <span v-if="greaterAffixCount(slot) > 0" class="inline-flex shrink-0 items-center gap-0.5">
                          <span
                            v-for="n in greaterAffixCount(slot)"
                            :key="n"
                            class="d4-ga-star h-3.5 w-3.5"
                          />
                        </span>
                        <p :class="cn('truncate text-[13px] leading-[18px] font-semibold', slotRarityTitleClass(slot.rarity))">
                          {{ slot.itemName }}
                        </p>
                      </div>
                      <p class="truncate text-[11px] leading-[15px] text-ink-secondary tabular-nums">
                        {{ slot.slotDisplayName }} · {{ slot.itemPower > 0 ? `IP ${slot.itemPower}` : '未录入' }}
                      </p>
                      <p v-if="slot.horadricText" class="truncate text-[11px] leading-[15px] text-ink-gold">
                        ✦ {{ slot.horadricText }}
                      </p>
                    </div>
                    <D4ItemFrame
                      :rarity="slot.rarity"
                      :image-src="slot.iconUrl"
                      :fallback-icon-src="slot.slotIconUrl || getSlotIconUrl(slot.slotKey)"
                      :slot-label="slot.slotDisplayName"
                      :sockets="slot.sockets.length"
                      :filled-sockets="countFilledSockets(slot)"
                      :socket-icons="socketIconsList(slot)"
                      :live-state="slot.liveState"
                    />
                  </button>
                </TooltipTrigger>
                <TooltipPortal>
                  <TooltipContent side="left" :side-offset="12" class="z-50 max-h-[calc(100dvh-8px)] overflow-y-auto p-3" :collision-padding="4">
                    <D4ItemTooltip
                      :name="slot.itemName"
                      :slot-name="`${slot.slotDisplayName} · ${slot.itemType}`"
                      :rarity="slot.rarity"
                      :item-power="slot.itemPower || 800"
                      :quality="slot.quality"
                      :base-stat-text="slot.baseStatText"
                      :drop-source="slot.dropSource"
                      :image-src="slot.iconUrl"
                      :fallback-icon-src="slot.slotIconUrl || getSlotIconUrl(slot.slotKey)"
                      :sockets="slot.sockets"
                      :greater-count="greaterAffixCount(slot)"
                      :affixes="slot.affixes"
                      :aspect-name="slot.aspectName"
                      :aspect-description="slot.aspectDescription"
                      :aspect-icon-url="slot.aspectIconUrl"
                      :transfigured-text="slot.transfiguredText || undefined"
                      :horadric-text="slot.horadricText || undefined"
                      :flavor-text="slot.flavorText"
                      :live-gap-text="slot.liveState === 'none' ? undefined : slot.liveGapText"
                    />
                  </TooltipContent>
                </TooltipPortal>
              </TooltipRoot>
            </div>

            <!-- 底部交互引导角标 -->
            <div class="absolute right-3 bottom-2 z-10 flex items-center gap-2">
              <span class="rounded-sm border border-edge-subtle bg-surface-1/90 px-2 py-0.5 text-[11px] leading-[15px] text-ink-secondary tabular-nums">
                {{
                  paperdollMode === 'target'
                    ? `悬停看目标原版卡 · 我的实机命中 ${context.overallReadinessPercent}%`
                    : `当前：我的游戏实机提取 · 成型度 ${context.overallReadinessPercent}%`
                }}
              </span>
              <AppButton
                v-if="paperdollMode === 'live'"
                variant="secondary"
                size="sm"
                @click="emit('toggleCapture')"
              >
                <Radio class="h-3.5 w-3.5" />
                <span>{{ isCapturing ? '录制中' : '录制装备' }}</span>
              </AppButton>
              <AppButton
                variant="secondary"
                size="sm"
                @click="emit('openCompare')"
              >
                <GitCompare class="h-3.5 w-3.5 text-ink-gold" />
                <span>去对比与问 AI</span>
              </AppButton>
            </div>
          </div>
        </AppCard>

        <!-- 左栏②：主动技能栏 -->
        <AppCard variant="panel" padding="sm" class="space-y-2.5">
          <header class="flex items-center justify-between">
            <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">主动技能栏</h2>
            <AppBadge tone="gold" size="sm">
              {{ context.skills.activeBar.length }} / 6 槽 · 共 {{ context.skills.totalPoints }} 点
            </AppBadge>
          </header>
          <D4SkillBar v-if="context.skills.activeBar.length > 0" :skills="context.skills.activeBar" />
          <p v-else class="text-[12px] leading-[18px] text-ink-muted">
            当前变体未配置主动技能动作条。
          </p>

          <!-- 职业专属专精 / 巫师双附魔槽 -->
          <div
            v-if="context.expertise && context.expertise.items.length > 0"
            class="mt-2 border-t border-edge-subtle pt-2.5"
          >
            <div class="mb-2 flex items-center justify-between">
              <span class="text-[12px] leading-[18px] font-semibold text-ink-bronze">
                {{ context.expertise.title }}
              </span>
              <AppBadge tone="neutral" size="sm">{{ context.expertise.items.length }} 槽</AppBadge>
            </div>
            <div class="grid grid-cols-1 gap-2 sm:grid-cols-2">
              <div
                v-for="item in context.expertise.items"
                :key="item.key"
                class="flex items-center gap-2 rounded-sm border border-edge-gold/50 bg-surface-2 px-2.5 py-1.5"
              >
                <div class="d4-skill-slot-frame flex h-9 w-9 shrink-0 items-center justify-center overflow-hidden rounded-sm">
                  <img
                    v-if="item.iconUrl && !expertiseImgFailed[item.key]"
                    :src="item.iconUrl"
                    :alt="item.name"
                    class="h-full w-full object-cover"
                    @error="expertiseImgFailed[item.key] = true"
                  />
                </div>
                <div class="min-w-0 flex-1">
                  <p class="truncate text-[12px] leading-[17px] font-semibold text-ink-primary">{{ item.name }}</p>
                  <p class="truncate text-[11px] leading-[15px] text-ink-muted">{{ item.roleLabel }}</p>
                </div>
              </div>
            </div>
          </div>
        </AppCard>
      </div>

      <!-- 右栏（对齐暗黑核右区：S16 护身符星盘 + 符文之语 + 巅峰序列） -->
      <div class="space-y-4">
        <AppCard variant="panel" padding="sm" class="space-y-2">
          <header class="flex items-center justify-between">
            <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
              S16 赫拉迪姆护身符星盘
            </h2>
            <AppBadge tone="gold" size="sm">
              {{ (context.charms.seal ? 1 : 0) + context.charms.items.length }} 槽位
            </AppBadge>
          </header>
          <D4CharmOrbit :charms="context.charms" />
        </AppCard>

        <AppCard variant="panel" padding="sm" class="space-y-2.5">
          <header class="flex items-center justify-between">
            <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">符文之语连携</h2>
            <AppBadge tone="neutral" size="sm">{{ context.runes.length }} 组</AppBadge>
          </header>

          <div v-if="context.runes.length > 0" class="space-y-2">
            <D4RunePair
              v-for="(pair, idx) in context.runes"
              :key="idx"
              :ritual-name="pair.ritualName"
              :ritual-trigger="pair.ritualDescription || '触发仪式条件'"
              :ritual-icon-url="pair.ritualIconUrl"
              :invocation-name="pair.invocationName"
              :invocation-effect="pair.invocationDescription || '释放祈愿效果'"
              :invocation-icon-url="pair.invocationIconUrl"
            />
          </div>
          <p v-else class="text-[12px] leading-[18px] text-ink-muted">
            当前变体未配置符文之语。
          </p>
        </AppCard>

        <AppCard variant="panel" padding="sm" class="space-y-2.5">
          <header class="flex items-center justify-between">
            <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">巅峰序列与雕文</h2>
            <AppBadge tone="gold" size="sm">
              {{ context.paragon.boards.length }} 盘 · {{ context.paragon.totalActiveNodes }} 点
            </AppBadge>
          </header>

          <div v-if="context.paragon.boards.length > 0" class="space-y-1.5">
            <button
              v-for="board in context.paragon.boards"
              :key="board.boardKey"
              type="button"
              class="flex w-full items-center justify-between gap-2 rounded-sm border border-edge-subtle bg-surface-2 px-2.5 py-2 text-left transition-colors duration-120 hover:border-edge-gold hover:bg-surface-3 cursor-pointer"
              @click="emit('jumpParagon', board.boardKey)"
            >
              <div class="flex min-w-0 items-center gap-2">
                <span class="rounded-sm bg-surface-1 px-1.5 py-0.5 text-[11px] leading-[15px] font-semibold tabular-nums text-ink-bronze">
                  #{{ board.index + 1 }}
                </span>
                <div class="min-w-0">
                  <p class="truncate text-[13px] leading-[20px] font-medium text-ink-primary">
                    {{ board.boardName }}
                  </p>
                  <p class="truncate text-[11px] leading-[15px] text-ink-muted tabular-nums">
                    {{ board.activeCount }} 节点
                    <span v-if="board.glyph"> · {{ board.glyph.name }} (Lv.{{ board.glyph.rank }})</span>
                  </p>
                </div>
              </div>

              <div class="flex shrink-0 items-center gap-1.5">
                <img
                  v-if="board.glyph?.iconUrl && !glyphIconFailed[board.boardKey]"
                  :src="board.glyph.iconUrl"
                  :alt="board.glyph.name"
                  class="h-6 w-6 rounded-full border border-edge-gold object-cover"
                  @error="glyphIconFailed[board.boardKey] = true"
                />
                <AppBadge v-if="board.rotate % 4 !== 0" tone="warning" size="sm">
                  <RotateCw class="h-3 w-3" />
                  <span>旋转 {{ board.rotate % 4 }} 次</span>
                </AppBadge>
                <ChevronRight class="h-4 w-4 text-ink-muted" />
              </div>
            </button>
          </div>

          <AppEmptyState
            v-else
            title="暂无巅峰数据"
            description="导入暗黑核 BD 或切换包含巅峰的阶段变体。"
            :icon="Compass"
          />
        </AppCard>
      </div>
    </div>
  </div>
</template>
