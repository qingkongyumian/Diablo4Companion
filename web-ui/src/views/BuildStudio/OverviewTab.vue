<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { ChevronRight, Compass, RotateCw } from 'lucide-vue-next';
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
import { getClassIconUrl, getSlotIconUrl } from '@/lib/staticAssets';

interface Props {
  context: StudioContextDto;
  diagnostics?: SnapshotDiagnosticsPayload | null;
}

const props = defineProps<Props>();

const emit = defineEmits<{
  selectSlot: [slotKey: string];
  jumpParagon: [boardKey: string];
}>();

const portraitFailed = ref(false);
watch(() => props.context.paperdollUrl, () => { portraitFailed.value = false; });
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
      itemName: targetSlot.slotDisplayName,
      flavorText: '',
      itemPower: 0,
      quality: 0,
      baseStatText: '',
      dropSource: '',
      iconUrl: targetSlot.slotIconUrl || getSlotIconUrl(targetSlot.slotKey),
      sockets: [],
      affixes: [],
      aspectName: '',
      aspectDescription: '',
      horadricText: '',
      transfiguredText: '',
      liveState: 'none',
      liveGapText: diag?.recommendedAction || '尚未录入游戏实机装备',
      hasEquipped: false,
    };
  }

  return {
    ...targetSlot,
    baseStatText: '',
    flavorText: '',
    iconUrl: eq.aspectOrUniqueName && eq.aspectOrUniqueName === targetSlot.itemName
      ? targetSlot.iconUrl : targetSlot.slotIconUrl,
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
const columns = computed(() => (['left', 'right'] as const).map((side) => ({
  side,
  slots: displaySlots.value.filter((slot) => slot.side === side),
})));

function greaterAffixCount(slot: StudioSlotDto): number {
  return Math.min(4, slot.affixes.filter((a) => a.greater).length);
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
  <div class="grid grid-cols-1 items-start gap-4 lg:grid-cols-[minmax(0,1.12fr)_minmax(420px,0.9fr)]">
    <div class="min-w-0 space-y-4">
      <AppCard padding="none" class="overflow-hidden">
        <header class="flex items-center justify-between gap-2 px-3 py-2">
          <h2 class="flex items-center gap-2 text-[14px] leading-[20px] font-semibold text-ink-primary">
            <img
              :src="context.classIconUrl || getClassIconUrl(context.classShortCode || context.classKey)"
              alt=""
              class="h-5 w-5 object-contain"
            />
            {{ context.className }}装备
          </h2>
          <div class="flex gap-1" role="group" aria-label="装备来源">
            <AppButton
              v-for="mode in (['target', 'live'] as const)"
              :key="mode"
              size="sm"
              variant="ghost"
              :aria-pressed="paperdollMode === mode"
              :class="paperdollMode === mode ? 'border-edge-gold bg-brand-gold-soft text-ink-gold' : ''"
              @click="paperdollMode = mode"
            >
              {{ mode === 'target' ? '目标配装' : `我的装备 ${context.capturedSlotCount}/${context.activeSlotCount}` }}
            </AppButton>
          </div>
        </header>

        <AppEmptyState
          v-if="!displaySlots.length"
          title="当前阶段暂无装备"
          description="可切换到其他阶段查看配装。"
          :icon="Compass"
        />
        <div v-else class="relative isolate overflow-hidden border-t border-edge-gold/50 bg-surface-0">
          <img
            v-if="context.paperdollUrl && !portraitFailed"
            :src="context.paperdollUrl"
            alt=""
            class="pointer-events-none absolute inset-0 -z-20 h-full w-full object-cover object-top"
            @error="portraitFailed = true"
          />
          <img
            v-else
            :src="context.classIconUrl || getClassIconUrl(context.classShortCode || context.classKey)"
            alt=""
            class="absolute inset-0 -z-20 m-auto h-32 w-32 object-contain opacity-40"
            @error="($event.target as HTMLImageElement).hidden = true"
          />
          <div class="absolute inset-0 -z-10 bg-linear-to-r from-surface-0/90 via-surface-0/10 to-surface-0/90" />
          <div class="grid grid-cols-2 gap-x-[20%] p-4">
            <div
              v-for="{ side, slots } in columns"
              :key="side"
              class="flex min-w-0 flex-col justify-between gap-3"
              :class="side === 'right' && 'items-end'"
            >
              <TooltipRoot v-for="slot in slots" :key="slot.slotKey" :delay-duration="120">
                <TooltipTrigger as-child>
                  <button
                    type="button"
                    :data-slot-key="slot.slotKey"
                    :aria-label="[slot.slotDisplayName, slot.itemName, slot.liveGapText].filter(Boolean).join(' ')"
                    :class="cn(
                      'group/gear flex max-w-full cursor-pointer items-start gap-2 rounded-sm text-left focus-visible:outline-edge-gold-bright',
                      side === 'right' && 'flex-row-reverse text-right',
                    )"
                    @click="emit('selectSlot', slot.slotKey)"
                  >
                    <D4ItemFrame
                      :rarity="slot.rarity"
                      :image-src="slot.iconUrl"
                      :fallback-icon-src="slot.slotIconUrl || getSlotIconUrl(slot.slotKey)"
                      :slot-label="slot.slotDisplayName"
                      :sockets="slot.sockets.length"
                      :filled-sockets="slot.sockets.length"
                      :socket-icons="slot.sockets.map(s => s.iconUrl || '')"
                      :live-state="slot.liveState"
                      class="group-hover/gear:ring-1 group-hover/gear:ring-edge-gold-bright"
                    />
                    <span class="min-w-0 pt-1">
                      <span :class="cn('line-clamp-2 text-[14px] leading-[20px] font-semibold break-words', slotRarityTitleClass(slot.rarity))">
                        {{ slot.itemName }}
                      </span>
                      <span v-if="paperdollMode === 'live' && !slot.hasEquipped" class="text-[12px] text-ink-secondary">未录入</span>
                      <span v-else class="inline-flex items-center gap-0.5">
                        <span v-for="n in greaterAffixCount(slot)" :key="n" class="d4-ga-star h-4 w-4" />
                      </span>
                    </span>
                  </button>
                </TooltipTrigger>
                <TooltipPortal>
                  <TooltipContent :side="side === 'left' ? 'right' : 'left'" :side-offset="12" class="z-50 max-h-[calc(100dvh-8px)] overflow-y-auto p-3" :collision-padding="4">
                    <p v-if="paperdollMode === 'live' && !slot.hasEquipped" class="rounded-md border border-edge-strong bg-surface-4 p-3 text-ink-secondary">
                      {{ slot.slotDisplayName }}尚未录入。开启录制后，在游戏中悬停装备。
                    </p>
                    <D4ItemTooltip
                      v-else
                      :name="slot.itemName"
                      :slot-name="`${slot.slotDisplayName} · ${slot.itemType}`"
                      :rarity="slot.rarity"
                      :item-power="slot.itemPower"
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
          </div>
          <div v-if="context.skills.activeBar.length" class="bg-linear-to-t from-surface-0 to-transparent px-3 pb-3">
            <D4SkillBar compact :skills="context.skills.activeBar" />
          </div>
        </div>
      </AppCard>

      <AppCard v-if="context.expertise?.items.length" padding="sm">
        <div>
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
                  <span v-if="board.glyph"> · {{ board.glyph.name }}<template v-if="board.glyph.rank > 0"> (Lv.{{ board.glyph.rank }})</template></span>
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
</template>
