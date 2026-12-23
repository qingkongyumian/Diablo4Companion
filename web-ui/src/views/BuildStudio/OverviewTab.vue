<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { Bookmark, Check, ChevronRight, Compass, Hexagon, Layers, Orbit, Shield, Star, Zap } from 'lucide-vue-next';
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
  D4RunePair,
  D4SkillBar,
} from '@/components/d4';
import StudioEquipmentDetails from './StudioEquipmentDetails.vue';
import D4Inspect from '@/components/d4/D4Inspect.vue';
import { presetsApi } from '@/api/endpoints';
import { useToast } from '@/composables/useToast';
import { AppBadge, AppButton, AppCard, AppDrawer, AppEmptyState } from '@/components/ui';
import { cn } from '@/lib/cn';
import { getClassIconUrl, getSlotIconUrl, getStaticIconUrl } from '@/lib/staticAssets';

interface Props {
  context: StudioContextDto;
  original?: boolean;
  switching?: boolean;
  diagnostics?: SnapshotDiagnosticsPayload | null;
}

const props = defineProps<Props>();

const emit = defineEmits<{
  selectSlot: [slotKey: string];
  switchStage: [name: string];
  skills: [];
  paragon: [];
  progressUpdated: [progress: { completedSlots: string[]; favorite: boolean }];
  affixes: [];
  jumpParagon: [boardKey: string];
}>();

const portraitFailed = ref(false);
watch(() => props.context.paperdollUrl, () => { portraitFailed.value = false; });
const expertiseImgFailed = ref<Record<string, boolean>>({});
const paperdollMode = ref<'target' | 'live'>('target');

const toast = useToast();
const drawer = ref<'item' | 'progress' | 'favorites' | null>(null);
const pinnedKey = ref('');
const hoveredKey = ref('');
const savingProgress = ref(false);
const completed = computed(() => new Set(props.context.completedSlots ?? []));
const completedCount = computed(() => props.context.slots.filter(slot => completed.value.has(slot.slotKey)).length);
const remaining = computed(() => props.context.slots.filter(slot => !completed.value.has(slot.slotKey)));
const pinnedSlot = computed(() => props.context.slots.find(slot => slot.slotKey === pinnedKey.value));

watch(() => props.context.presetName, () => { drawer.value = null; hoveredKey.value = ''; });

function pin(slotKey: string) {
  if (props.original) {
    emit('selectSlot', slotKey);
    return;
  }
  pinnedKey.value = slotKey;
  drawer.value = 'item';
}

function pinOnAlt(event: KeyboardEvent) {
  if (event.key === 'Alt' && !event.repeat && !event.ctrlKey && !event.shiftKey && !event.metaKey && hoveredKey.value && !drawer.value && !props.original) {
    event.preventDefault();
    pin(hoveredKey.value);
  }
}

onMounted(() => window.addEventListener('keydown', pinOnAlt));
onBeforeUnmount(() => window.removeEventListener('keydown', pinOnAlt));

async function updateProgress(slotKey?: string) {
  if (savingProgress.value || !props.context.presetName) return;
  const name = props.context.presetName;
  savingProgress.value = true;
  try {
    const progress = await presetsApi.updateStageProgress(name, slotKey
      ? { slotKey, completed: !completed.value.has(slotKey) }
      : { favorite: !props.context.favorite });
    if (props.context.presetName === name) emit('progressUpdated', progress);
  } catch (error) {
    toast.warning(error instanceof Error ? error.message : String(error));
  } finally {
    savingProgress.value = false;
  }
}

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

const displaySlots = computed(() => props.original ? props.context.slots.map(projectDisplaySlot) : props.context.slots);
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
  <div
    class="overview grid items-start gap-4"
    :class="{ 'overview--original': original }"
  >
    <div class="min-w-0 space-y-4">
      <AppCard padding="none" class="overflow-hidden" :class="!original ? 'border-edge-gold/50' : ''">
        <header class="flex min-h-11 items-center gap-2 px-4 py-2" :class="{ 'justify-between': original }">
          <h2 class="flex items-center gap-2 text-[14px] leading-[20px] font-semibold text-ink-primary">
            <Shield v-if="!original" class="h-4 w-4 text-ink-gold" />
            <img
              v-else :src="context.classIconUrl || getClassIconUrl(context.classShortCode || context.classKey)"
              alt=""
              class="h-5 w-5 object-contain"
            />
            {{ original ? context.className + "装备" : "目标装备" }}
          </h2>
          <template v-if="!original">
            <AppButton variant="icon" size="sm" :tooltip="context.favorite ? '取消收藏阶段' : '收藏阶段'" :aria-pressed="Boolean(context.favorite)" :disabled="savingProgress" @click="updateProgress()">
              <Star class="h-4 w-4 text-ink-gold" :fill="context.favorite ? 'currentColor' : 'none'" />
            </AppButton>
            <span class="ml-auto hidden text-[12px] text-ink-secondary min-[1150px]:inline">悬停预览 · 点击固定</span>
          </template>
          <div v-else class="flex gap-1" role="group" aria-label="装备来源">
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
        <div v-else class="relative isolate overflow-hidden bg-surface-0">
          <img
            v-if="context.paperdollUrl && !portraitFailed"
            :src="context.paperdollUrl"
            alt=""
            class="paperdoll-portrait pointer-events-none absolute inset-0 -z-20 h-full w-full object-contain"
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
          <div class="grid grid-cols-2 gap-x-[20%] px-4 pb-4 pt-1">
            <div
              v-for="{ side, slots } in columns"
              :key="side"
              class="flex min-w-0 flex-col justify-between gap-3" :class="side === 'right' ? 'items-end' : undefined"
            >
              <TooltipRoot v-for="slot in slots" :key="slot.slotKey" :delay-duration="120" :disabled="Boolean(drawer)">
                <TooltipTrigger as-child>
                  <button
                    type="button"
                    :data-slot-key="slot.slotKey"
                    :aria-label="[slot.slotDisplayName, slot.itemName, slot.liveGapText].filter(Boolean).join(' ')"
                    :class="cn(
                      'group/gear flex max-w-full cursor-pointer items-start gap-2 rounded-sm text-left focus-visible:outline-edge-gold-bright',
                      side === 'right' && 'flex-row-reverse text-right',
                      !original && 'min-h-[76px] items-center rounded-sm py-1 hover:bg-surface-2/50',
                    )"
                    @pointerenter="hoveredKey = slot.slotKey"
                    @pointerleave="hoveredKey = ''"
                    @click="pin(slot.slotKey)"
                  >
                    <D4ItemFrame
                      :rarity="slot.rarity"
                      :size="original ? 'md' : 'sm'"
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
                      <span v-if="!original" class="block text-[12px] text-ink-secondary">{{ slot.slotDisplayName }} · {{ slot.affixes.length }} 词缀</span>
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
                    <StudioEquipmentDetails v-else :equipment="slot" />
                  </TooltipContent>
                </TooltipPortal>
              </TooltipRoot>
            </div>
          </div>
          <div v-if="original && context.skills.activeBar.length" class="bg-linear-to-t from-surface-0 to-transparent px-3 pb-3">
            <D4SkillBar compact :skills="context.skills.activeBar" />
          </div>
        </div>
      </AppCard>

      <AppCard
        v-if="(!original && context.skills.activeBar.length) || context.expertise?.items.length"
        padding="md" class="space-y-2 xl:min-h-[178px]"
      >
        <header v-if="!original && context.skills.activeBar.length" class="flex items-center gap-2">
          <Zap class="h-4 w-4 text-ink-gold" />
          <h2 class="text-[14px] font-semibold">主动技能</h2>
          <AppButton class="ml-auto" variant="ghost" size="sm" @click="emit('skills')">技能搭配<ChevronRight class="h-4 w-4" /></AppButton>
        </header>
        <D4SkillBar v-if="!original && context.skills.activeBar.length" compact :skills="context.skills.activeBar" />
        <div v-if="context.expertise?.items.length" class="flex flex-wrap items-center justify-center gap-2 border-t border-edge-subtle pt-2">
          <h2 class="text-[12px] font-medium text-ink-secondary">{{ original ? context.expertise.title : context.expertise.items[0].roleLabel.replace(/\s*#\d+$/, '') }}</h2>
          <D4Inspect
            v-for="item in context.expertise.items" :key="item.key"
            :name="item.name" :subtitle="item.roleLabel" :icon-url="item.iconUrl" side="top"
          >
            <template #default="{ pin: pinDetails }">
              <AppButton variant="ghost" size="sm" @click="pinDetails">
                <img
                  v-if="item.iconUrl && !expertiseImgFailed[item.key]"
                  :src="item.iconUrl" alt="" class="h-5 w-5 object-contain"
                  @error="expertiseImgFailed[item.key] = true"
                />
                {{ item.name }}
              </AppButton>
            </template>
            <template #details><p class="whitespace-pre-line">{{ item.description || '来源未提供职业机制详情。' }}</p></template>
          </D4Inspect>
        </div>
      </AppCard>
    </div>

    <!-- 右栏（对齐暗黑核右区：S16 护身符星盘 + 符文之语 + 巅峰序列） -->
    <div class="min-w-0 space-y-4">
      <AppCard variant="panel" padding="sm" class="space-y-2">
        <header class="flex items-center justify-between">
          <h2 class="flex items-center gap-2 text-[14px] leading-5 font-semibold">
            <Orbit class="h-4 w-4 text-ink-gold" />赫拉迪姆护身符
          </h2>
          <AppBadge tone="gold" size="sm">
            {{ (context.charms.seal ? 1 : 0) + context.charms.items.length }} 槽位
          </AppBadge>
        </header>
        <D4CharmOrbit :charms="context.charms" />
      </AppCard>

      <AppCard variant="panel" padding="md" class="space-y-2">
        <header class="flex items-center justify-between">
          <h2 class="flex items-center gap-2 text-[14px] leading-5 font-semibold"><Hexagon class="h-4 w-4 text-ink-gold" />{{ original ? '符文之语连携' : '符文之语' }}</h2>
        </header>

        <div v-if="context.runes.length > 0" class="space-y-2">
          <D4RunePair
            v-for="(pair, idx) in context.runes"
            :key="idx"
            :ritual-name="pair.ritualName"
            :ritual-trigger="pair.ritualDescription"
            :ritual-icon-url="pair.ritualIconUrl"
            :invocation-name="pair.invocationName"
            :invocation-effect="pair.invocationDescription"
            :invocation-icon-url="pair.invocationIconUrl"
          />
        </div>
        <p v-else class="text-[12px] leading-[18px] text-ink-muted">
          当前变体未配置符文之语。
        </p>
      </AppCard>

      <AppCard variant="panel" padding="md" class="space-y-2.5 xl:min-h-[196px]">
        <header class="flex items-center justify-between gap-2">
          <h2 class="flex items-center gap-2 text-[14px] leading-5 font-semibold">
            <Layers class="h-4 w-4 text-ink-gold" />巅峰 · {{ context.paragon.totalActiveNodes }} 点
          </h2>
          <AppButton v-if="context.paragon.boards.length" variant="ghost" size="sm" @click="emit('paragon')">
            查看巅峰盘<ChevronRight class="h-4 w-4" />
          </AppButton>
        </header>

        <div v-if="context.paragon.boards.length" class="grid grid-cols-5 gap-1">
          <D4Inspect
            v-for="board in context.paragon.boards" :key="board.boardKey"
            :name="board.glyph?.name || board.boardName" :subtitle="board.boardName"
            :icon-url="board.glyph?.iconUrl" side="top"
          >
            <template #default>
              <AppButton
                variant="ghost" class="h-auto min-w-0 flex-col gap-1 px-1 py-2"
                :aria-label="`查看巅峰盘 ${board.boardName}`" @click="emit('jumpParagon', board.boardKey)"
              >
                <img
                  :key="board.glyph?.iconUrl" :src="board.glyph?.iconUrl || getStaticIconUrl('sigil_icon.png')" alt="" class="h-8 w-8 object-contain"
                  @error="(event) => { const image = event.target as HTMLImageElement; if (image.src !== getStaticIconUrl('sigil_icon.png')) image.src = getStaticIconUrl('sigil_icon.png'); else image.hidden = true; }"
                />
                <span class="w-full truncate">{{ board.glyph?.name || board.boardName }}</span>
                <span class="text-[11px] text-ink-secondary">{{ board.activeCount }} 点</span>
              </AppButton>
            </template>
            <template #details>
              <p>旋转 {{ board.rotate % 4 }} 次 · {{ board.activeCount }} 点</p>
              <p v-if="board.glyph?.rank">雕文等级 {{ board.glyph.rank }}</p>
              <p class="whitespace-pre-line">{{ board.glyph?.effectDesc || '来源未提供雕文效果。' }}</p>
            </template>
          </D4Inspect>
        </div>

        <AppEmptyState v-else description="当前阶段暂无巅峰盘。" :icon="Compass" />
      </AppCard>
    </div>

    <div v-if="!original" class="overview__stages min-w-0 space-y-4">
      <AppCard v-if="context.variants.length" padding="sm">
        <header class="mb-2 flex items-center gap-2">
          <Layers class="h-4 w-4 text-ink-gold" />
          <h2 class="text-[14px] font-semibold">构筑阶段</h2>
          <AppButton variant="icon" size="sm" class="ml-auto" tooltip="我的收藏" @click="drawer = 'favorites'"><Bookmark class="h-4 w-4" /></AppButton>
          <span class="text-[12px] text-ink-secondary">{{ context.variants.findIndex(stage => stage.isSelected) + 1 }} / {{ context.variants.length }}</span>
        </header>
        <AppButton
          v-for="(stage, index) in context.variants" :key="stage.id ?? stage.name"
          variant="ghost" class="h-auto min-h-8 w-full justify-start px-2 text-left xl:min-h-[33px]"
          :aria-current="stage.isSelected ? 'step' : undefined"
          :class="stage.isSelected ? 'border-edge-gold/60 bg-brand-gold-soft text-ink-gold' : ''"
          :disabled="switching" @click="emit('switchStage', stage.id ?? stage.name)"
        >
          <span class="text-[12px] text-ink-secondary">{{ String(index + 1).padStart(2, '0') }}</span>
          <span class="min-w-0 flex-1 whitespace-normal break-words">{{ stage.name }}</span>
          <Check v-if="stage.isSelected" class="h-4 w-4 shrink-0" />
        </AppButton>
      </AppCard>
      <AppCard padding="sm" class="space-y-2">
        <h2 class="text-[14px] font-semibold">配装清单</h2>
        <div class="flex items-baseline justify-between gap-2">
          <p class="text-[20px] font-semibold text-ink-gold">
            {{ context.slots.length ? Math.round(completedCount * 100 / context.slots.length) : 0 }}%
          </p>
          <p class="text-[12px] text-ink-secondary">{{ completedCount }} / {{ context.slots.length }} 已达成</p>
        </div>
        <div
          v-if="context.slots.length" role="progressbar" aria-label="配装进度"
          :aria-valuenow="completedCount" :aria-valuemax="context.slots.length" aria-valuemin="0"
          class="flex gap-1"
        >
          <span
            v-for="index in context.slots.length" :key="index" class="h-1 flex-1 rounded-sm"
            :class="index <= completedCount ? 'bg-edge-gold-bright' : 'bg-edge-strong'"
          />
        </div>
        <p v-if="remaining.length" class="text-[12px] text-ink-secondary">待提升部位</p>
        <AppButton
          v-for="slot in remaining.slice(0, 3)" :key="slot.slotKey" variant="ghost"
          class="w-full justify-start px-1" @click="pin(slot.slotKey)"
        >
          <span class="shrink-0">{{ slot.slotDisplayName }}</span>
          <span class="min-w-0 flex-1 truncate text-right text-[11px] text-ink-secondary">{{ slot.affixes[0]?.label }}</span>
          <ChevronRight class="h-4 w-4 shrink-0" />
        </AppButton>
        <AppButton v-if="context.slots.length" variant="secondary" class="w-full" @click="drawer = 'progress'">管理部位进度<ChevronRight class="h-4 w-4" /></AppButton>
      </AppCard>
    </div>
    <AppDrawer
      :open="Boolean(drawer)" :title="drawer === 'item' ? (pinnedSlot?.itemName || '装备详情') : drawer === 'favorites' ? '我的收藏' : '管理部位进度'"
      :width="drawer === 'item' ? '480' : '380'" @update:open="value => { if (!value) drawer = null; }"
    >
      <template v-if="drawer === 'item' && pinnedSlot">
        <StudioEquipmentDetails :equipment="pinnedSlot" />
        <div class="mt-3 flex flex-wrap gap-2">
          <AppButton size="sm" @click="drawer = null; emit('affixes')">全部词缀</AppButton>
          <AppButton size="sm" @click="drawer = null; emit('selectSlot', pinnedKey)">快照对比</AppButton>
          <AppButton variant="primary" size="sm" :disabled="savingProgress" @click="updateProgress(pinnedKey)">
            {{ completed.has(pinnedKey) ? '撤销达成' : '标记为已达成' }}
          </AppButton>
        </div>
      </template>
      <template v-else-if="drawer === 'progress'">
        <label v-for="slot in context.slots" :key="slot.slotKey" class="flex min-h-10 items-center gap-2 border-b border-edge-subtle">
          <input type="checkbox" :checked="completed.has(slot.slotKey)" :disabled="savingProgress" class="accent-edge-gold-bright" @change="updateProgress(slot.slotKey)" />
          <span>{{ slot.slotDisplayName }} · {{ slot.itemName }}</span>
        </label>
      </template>
      <template v-else-if="drawer === 'favorites'">
        <AppButton
          v-for="stage in context.variants.filter(candidate => candidate.favorite)" :key="stage.id ?? stage.name"
          variant="ghost" class="w-full justify-start" @click="drawer = null; emit('switchStage', stage.id ?? stage.name)"
        >
          {{ stage.name }}
        </AppButton>
        <AppEmptyState v-if="!context.variants.some(stage => stage.favorite)" description="点击装备区标题旁的星标收藏当前阶段。" />
      </template>
    </AppDrawer>
  </div>
</template>

<style scoped>
.overview {
  grid-template-columns: minmax(0, 1.42fr) minmax(0, 1fr) 240px;
}
.overview--original {
  grid-template-columns: minmax(0, 1.12fr) minmax(0, 0.9fr);
}
.paperdoll-portrait {
  mask-image: linear-gradient(90deg, transparent 8%, var(--color-surface-0) 35% 65%, transparent 92%);
}
@media (max-width: 1230px) {
  .overview { grid-template-columns: minmax(0, 1.42fr) minmax(0, 1fr); }
  .overview__stages { grid-column: 1 / -1; }
}
@media (max-width: 1023px) {
  .overview { grid-template-columns: minmax(0, 1fr); }
}
</style>
