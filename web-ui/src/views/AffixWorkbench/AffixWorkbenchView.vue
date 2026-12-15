<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { observeElementRect, useVirtualizer } from '@tanstack/vue-virtual';
import {
  Check,
  Filter,
  Flame,
  RotateCcw,
  Sparkles,
  Wand2,
} from 'lucide-vue-next';
import {
  AppBadge,
  AppButton,
  AppEmptyState,
  AppSearchInput,
  AppSelect,
  AppSkeleton,
  type SelectOption,
} from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { CLASS_META, RULE_COLOR_OPTIONS, getRuleColorOption, type RuleColorKey } from '@/lib/ruleColors';
import { getCategoryIconUrl, getClassIconUrl, getRuneTypeIconUrl, getSlotIconUrl, getStaticIconUrl } from '@/lib/staticAssets';
import { useAffixesStore } from '@/stores/affixes';
import type {
  CatalogAffixDto,
  CatalogAspectDto,
  CatalogRuneDto,
  CatalogSigilDto,
  CatalogUniqueDto,
  PresetRuleEntryDto,
  WorkbenchCategory,
} from '@/api/types';
import EnchantPoolDrawer from './EnchantPoolDrawer.vue';

const store = useAffixesStore();
const toast = useToast();

const searchRef = ref<InstanceType<typeof AppSearchInput> | null>(null);
const scrollParentRef = ref<HTMLElement | null>(null);

const categoryTabs: { key: WorkbenchCategory; label: string }[] = [
  { key: 'affix', label: '词缀' },
  { key: 'aspect', label: '威能' },
  { key: 'unique', label: '暗金' },
  { key: 'sigil', label: '噩梦徽记' },
  { key: 'rune', label: '符文' },
];

const presetOptions = computed<SelectOption[]>(() =>
  store.presets.map((p) => ({
    value: p.name,
    label: p.name,
  })),
);

const totalCatalogCount = computed(() => {
  if (!store.catalog) return 0;
  switch (store.category) {
    case 'affix':
      return store.catalog.affixes.length;
    case 'aspect':
      return store.catalog.aspects.length;
    case 'unique':
      return store.catalog.uniques.length;
    case 'sigil':
      return store.catalog.sigils.length;
    case 'rune':
    default:
      return store.catalog.runes.length;
  }
});

const virtualizerOptions = computed(() => ({
  count: store.activeItems.length,
  getScrollElement: () => scrollParentRef.value,
  estimateSize: () => {
    if (store.category === 'affix') return 96;
    if (store.category === 'aspect') return 112;
    if (store.category === 'unique') return 90;
    return 76;
  },
  overscan: 8,
  initialRect: { width: 800, height: 600 },
  observeElementRect: (instance: Parameters<typeof observeElementRect<HTMLElement>>[0], cb: Parameters<typeof observeElementRect<HTMLElement>>[1]) =>
    observeElementRect(instance, (rect) => {
      cb(rect.height > 0 ? rect : { width: rect.width || 800, height: 600 });
    }),
}));

const virtualizer = useVirtualizer(virtualizerOptions);
const virtualItems = computed(() => virtualizer.value.getVirtualItems());
const totalHeight = computed(() => virtualizer.value.getTotalSize());

watch(
  () => [
    store.category,
    store.searchQuery,
    store.selectedClassIndex,
    store.selectedSlotKey,
    store.onlySelected,
    store.onlyTempering,
    store.onlySeasonalCharm,
    store.onlySeasonalSigils,
  ],
  async () => {
    if (scrollParentRef.value) {
      scrollParentRef.value.scrollTop = 0;
    }
    await nextTick();
    virtualizer.value.measure();
  },
);

function handleGlobalKeyDown(e: KeyboardEvent) {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'f') {
    e.preventDefault();
    searchRef.value?.focus();
    return;
  }
  if (e.key === 'Escape' && !store.enchantPoolOpen && store.searchQuery) {
    store.searchQuery = '';
  }
}

onMounted(() => {
  void store.loadWorkbench();
  window.addEventListener('keydown', handleGlobalKeyDown);
});

onBeforeUnmount(() => {
  window.removeEventListener('keydown', handleGlobalKeyDown);
});

async function handlePresetSwitch(name: string) {
  try {
    await store.switchPreset(name);
    toast.success(`已切换并同步方案「${name}」`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

function getAffixSlotRule(id: string, slotKey: string): PresetRuleEntryDto | undefined {
  return store.affixRuleMap.get(id)?.find((r) => r.type === slotKey);
}

function getAspectSlotRule(id: string, slotKey: string): PresetRuleEntryDto | undefined {
  return store.aspectRuleMap.get(id)?.find((r) => r.type === slotKey);
}

function getPrimaryColorKey(cat: WorkbenchCategory, id: string): RuleColorKey {
  let first: PresetRuleEntryDto | undefined;
  if (cat === 'affix') first = store.affixRuleMap.get(id)?.[0];
  else if (cat === 'aspect') first = store.aspectRuleMap.get(id)?.[0];
  else if (cat === 'unique') first = store.uniqueRuleMap.get(id);
  else if (cat === 'sigil') first = store.sigilRuleMap.get(id);
  else first = store.runeRuleMap.get(id);
  return (first?.colorKey as RuleColorKey | undefined) ?? 'green';
}

function cycleColorKey(current: RuleColorKey): RuleColorKey {
  const idx = RULE_COLOR_OPTIONS.findIndex((c) => c.key === current);
  return RULE_COLOR_OPTIONS[(idx + 1) % RULE_COLOR_OPTIONS.length].key;
}

async function handleAffixSlotClick(affix: CatalogAffixDto, slotKey: string) {
  const existing = getAffixSlotRule(affix.id, slotKey);
  try {
    await store.toggleSlotMatrix({
      category: 'affix',
      id: affix.id,
      type: slotKey,
      enabled: !existing,
      isGreater: existing?.isGreater ?? false,
      isTempered: existing ? existing.isTempered : affix.isTempering,
      isImplicit: existing?.isImplicit ?? false,
    });
    toast.success(existing ? '已移除并保存' : '已启用并保存');
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleAspectSlotClick(aspect: CatalogAspectDto, slotKey: string) {
  const existing = getAspectSlotRule(aspect.id, slotKey);
  try {
    await store.toggleSlotMatrix({
      category: 'aspect',
      id: aspect.id,
      type: slotKey,
      enabled: !existing,
    });
    toast.success(existing ? '已移除威能规则' : '已启用威能规则');
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleToggleSimple(cat: 'unique' | 'sigil' | 'rune', id: string) {
  const isActive =
    cat === 'unique'
      ? store.uniqueRuleMap.has(id)
      : cat === 'sigil'
        ? store.sigilRuleMap.has(id)
        : store.runeRuleMap.has(id);
  try {
    await store.toggleSlotMatrix({
      category: cat,
      id,
      enabled: !isActive,
    });
    toast.success(!isActive ? '已加入方案并保存' : '已移出方案并保存');
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleCycleColor(cat: WorkbenchCategory, id: string) {
  const next = cycleColorKey(getPrimaryColorKey(cat, id));
  try {
    await store.updateRuleColor(cat, id, next);
    const label = getRuleColorOption(next).label;
    toast.success(`已调整标色为「${label}」`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleToggleAffixFlag(
  affixId: string,
  flag: 'isGreater' | 'isTempered' | 'isImplicit' | 'isAnyType',
  nextVal: boolean,
) {
  const list = store.affixRuleMap.get(affixId);
  if (!list || list.length === 0) return;
  try {
    await store.setRuleFlags({
      id: affixId,
      type: flag === 'isAnyType' ? '' : list[0].type,
      [flag]: nextVal,
    });
    toast.success('词缀条件已更新');
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleSigilTierChange(sigil: CatalogSigilDto, tier: string) {
  try {
    await store.setSigilTier(sigil.id, tier);
    toast.success(`已更新「${sigil.name}」为 ${tier} 级`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

function asAffix(row: unknown): CatalogAffixDto {
  return row as CatalogAffixDto;
}
function asAspect(row: unknown): CatalogAspectDto {
  return row as CatalogAspectDto;
}
function asUnique(row: unknown): CatalogUniqueDto {
  return row as CatalogUniqueDto;
}
function asSigil(row: unknown): CatalogSigilDto {
  return row as CatalogSigilDto;
}
function asRune(row: unknown): CatalogRuneDto {
  return row as CatalogRuneDto;
}

const slotGridVisible = computed(
  () => store.category === 'affix' || store.category === 'aspect' || store.category === 'unique',
);

function isRowEnabled(item: unknown): boolean {
  const id = (item as { id?: string } | undefined)?.id;
  if (!id) return false;
  switch (store.category) {
    case 'affix':
      return (store.affixRuleMap.get(id)?.length ?? 0) > 0;
    case 'aspect':
      return (store.aspectRuleMap.get(id)?.length ?? 0) > 0;
    case 'unique':
      return store.uniqueRuleMap.has(id);
    case 'sigil':
      return store.sigilRuleMap.has(id);
    case 'rune':
    default:
      return store.runeRuleMap.has(id);
  }
}
</script>

<template>
  <div class="flex h-full flex-col overflow-hidden md:flex-row">
    <!-- Template C 左侧筛选与已选统计栏 -->
    <aside class="shrink-0 overflow-y-auto border-b border-edge-subtle bg-surface-1 p-2.5 md:w-[232px] md:border-r md:border-b-0 xl:w-[256px]">
      <div class="space-y-2.5">
        <div>
          <label class="mb-1 block text-[11px] leading-[15px] font-semibold text-ink-muted">
            当前编辑方案（改动即时同步浮层）
          </label>
          <AppSelect
            :model-value="store.activePresetName"
            :options="presetOptions"
            placeholder="选择过滤方案"
            @update:model-value="handlePresetSwitch"
          />
        </div>

        <!-- 5 大分类切换 + 已选计数 -->
        <div>
          <p class="mb-1.5 text-[11px] leading-[15px] font-semibold text-ink-muted">
            规则类别
          </p>
          <div class="flex flex-wrap gap-1 md:flex-col">
            <button
              v-for="tab in categoryTabs"
              :key="tab.key"
              type="button"
              :class="[
                'flex items-center justify-between gap-2 rounded-sm border px-2.5 py-1.5 text-[12px] leading-[18px] font-medium transition-colors duration-120 cursor-pointer',
                store.category === tab.key
                  ? 'border-edge-gold bg-brand-gold-soft text-ink-gold'
                  : 'border-transparent bg-surface-2/60 text-ink-secondary hover:bg-surface-3 hover:text-ink-primary',
              ]"
              @click="store.category = tab.key"
            >
              <span class="flex items-center gap-1.5">
                <img
                  :src="getCategoryIconUrl(tab.key)"
                  :alt="tab.label"
                  class="h-4 w-4 shrink-0 object-contain"
                />
                <span>{{ tab.label }}</span>
              </span>
              <span class="rounded-full bg-surface-3 px-1.5 py-0.5 text-[11px] leading-[15px] tabular-nums text-ink-muted">
                {{ store.categoryCounts[tab.key] }}
              </span>
            </button>
          </div>
        </div>

        <!-- 8 职业颜色筛选 -->
        <div v-if="slotGridVisible">
          <div class="mb-1.5 flex items-center justify-between">
            <span class="text-[11px] leading-[15px] font-semibold text-ink-muted">职业过滤</span>
            <button
              v-if="store.selectedClassIndex !== null"
              type="button"
              class="text-[11px] leading-[15px] text-ink-gold hover:underline cursor-pointer"
              @click="store.selectedClassIndex = null"
            >
              全部
            </button>
          </div>
          <div class="grid grid-cols-4 gap-1">
            <button
              v-for="cls in CLASS_META"
              :key="cls.key"
              type="button"
              :title="cls.name"
              :class="[
                'flex items-center justify-center gap-1 rounded-sm border px-1.5 py-1 text-[11px] leading-[15px] transition-colors duration-120 cursor-pointer',
                store.selectedClassIndex === cls.index
                  ? cls.activeChipClass
                  : 'border-edge-subtle bg-surface-2 text-ink-secondary hover:text-ink-primary',
              ]"
              @click="store.selectedClassIndex = store.selectedClassIndex === cls.index ? null : cls.index"
            >
              <img :src="getClassIconUrl(cls.key)" :alt="cls.name" class="h-3.5 w-3.5 shrink-0 object-contain" />
              <span>{{ cls.shortName }}</span>
            </button>
          </div>
        </div>

        <!-- 部位筛选 -->
        <div v-if="slotGridVisible && store.catalog">
          <div class="mb-1.5 flex items-center justify-between">
            <span class="text-[11px] leading-[15px] font-semibold text-ink-muted">装备部位过滤</span>
            <button
              v-if="store.selectedSlotKey"
              type="button"
              class="text-[11px] leading-[15px] text-ink-gold hover:underline cursor-pointer"
              @click="store.selectedSlotKey = ''"
            >
              全部
            </button>
          </div>
          <div class="grid grid-cols-4 gap-1">
            <button
              v-for="slot in store.catalog.slots"
              :key="slot.key"
              type="button"
              :title="slot.label"
              :class="[
                'flex items-center justify-center gap-1 rounded-sm border px-1 py-1 text-[11px] leading-[15px] transition-colors duration-120 cursor-pointer',
                store.selectedSlotKey === slot.key
                  ? 'border-edge-gold bg-brand-gold-soft text-ink-gold'
                  : 'border-edge-subtle bg-surface-2 text-ink-secondary hover:text-ink-primary',
              ]"
              @click="store.selectedSlotKey = store.selectedSlotKey === slot.key ? '' : slot.key"
            >
              <img
                :src="slot.iconUrl || getSlotIconUrl(slot.key)"
                :alt="slot.label"
                class="h-3.5 w-3.5 shrink-0 object-contain"
              />
              <span>{{ slot.shortLabel }}</span>
            </button>
          </div>
        </div>

        <!-- 快捷过滤开关 -->
        <div class="space-y-1.5 border-t border-edge-subtle pt-2.5">
          <label class="flex items-center justify-between gap-2 text-[12px] leading-[18px] text-ink-secondary cursor-pointer">
            <span>仅看当前已启用规则</span>
            <input
              v-model="store.onlySelected"
              type="checkbox"
              class="h-3.5 w-3.5 accent-edge-gold cursor-pointer"
            />
          </label>
          <label
            v-if="store.category === 'affix'"
            class="flex items-center justify-between gap-2 text-[12px] leading-[18px] text-ink-secondary cursor-pointer"
          >
            <span>仅看回火 (Tempering)</span>
            <input
              v-model="store.onlyTempering"
              type="checkbox"
              class="h-3.5 w-3.5 accent-d4-tempered cursor-pointer"
            />
          </label>
          <label
            v-if="store.category === 'affix'"
            class="flex items-center justify-between gap-2 text-[12px] leading-[18px] text-ink-gold cursor-pointer"
          >
            <span class="flex items-center gap-1">
              <img :src="getStaticIconUrl('seasonal_icon.png')" alt="S16" class="h-3.5 w-3.5 object-contain" />
              仅看 S16 护身符词条
            </span>
            <input
              v-model="store.onlySeasonalCharm"
              type="checkbox"
              class="h-3.5 w-3.5 accent-edge-gold cursor-pointer"
            />
          </label>
          <label
            v-if="store.category === 'sigil'"
            class="flex items-center justify-between gap-2 text-[12px] leading-[18px] text-ink-secondary cursor-pointer"
          >
            <span>仅看赛季徽记</span>
            <input
              v-model="store.onlySeasonalSigils"
              type="checkbox"
              class="h-3.5 w-3.5 accent-edge-gold cursor-pointer"
            />
          </label>
        </div>

        <!-- 附魔池抽屉 & 重置 -->
        <div class="space-y-1.5 border-t border-edge-subtle pt-2.5">
          <AppButton
            variant="secondary"
            size="sm"
            class="w-full"
            @click="store.openEnchantPool()"
          >
            <Wand2 class="h-3.5 w-3.5 text-ink-gold" />
            附魔 / 回火词缀池
          </AppButton>
          <AppButton
            variant="ghost"
            size="sm"
            class="w-full"
            @click="store.resetFilters()"
          >
            <RotateCcw class="h-3.5 w-3.5" />
            重置全部筛选
          </AppButton>
        </div>
      </div>
    </aside>

    <!-- Template C 右侧高频虚拟列表主区 -->
    <section class="flex min-h-0 min-w-0 flex-1 flex-col overflow-hidden p-3 sm:p-4">
      <!-- 顶部固定检索 + 画笔工具栏 -->
      <div class="mb-3 flex flex-wrap items-center justify-between gap-2 shrink-0">
        <div class="flex min-w-0 flex-1 items-center gap-2">
          <AppSearchInput
            ref="searchRef"
            v-model="store.searchQuery"
            placeholder="搜索词缀描述、威能效果、暗金或地下城..."
            class="w-full max-w-[400px]"
          />
          <AppBadge tone="neutral" size="sm" class="shrink-0">
            显示 {{ store.activeItems.length }} / {{ totalCatalogCount }}
          </AppBadge>
        </div>

        <div class="flex flex-wrap items-center gap-2">
          <div class="flex items-center gap-1 rounded-md border border-edge-subtle bg-surface-1 px-2 py-1">
            <span class="hidden text-[11px] leading-[15px] text-ink-muted sm:inline">标框画笔:</span>
            <button
              v-for="c in RULE_COLOR_OPTIONS"
              :key="c.key"
              type="button"
              :title="`新增规则默认使用${c.label}`"
              :class="[
                'inline-flex h-4 w-4 items-center justify-center rounded-full border transition-transform cursor-pointer',
                c.dotClass,
                store.activeColorKey === c.key ? 'border-ink-primary scale-110' : 'border-transparent opacity-65 hover:opacity-100',
              ]"
              @click="store.activeColorKey = c.key"
            />
          </div>

          <AppButton variant="secondary" size="sm" @click="store.openEnchantPool()">
            <Wand2 class="h-3.5 w-3.5 text-ink-gold" />
            附魔池
          </AppButton>
        </div>
      </div>

      <!-- 加载骨架屏 -->
      <div v-if="store.loading && !store.catalog" class="space-y-2">
        <AppSkeleton class="h-[80px]" />
        <AppSkeleton class="h-[80px]" />
        <AppSkeleton class="h-[80px]" />
        <AppSkeleton class="h-[80px]" />
      </div>

      <!-- 空态 -->
      <AppEmptyState
        v-else-if="store.activeItems.length === 0"
        title="没有符合条件的条目"
        description="请尝试放宽职业、部位或“仅看已启用规则”过滤条件。"
        action-label="清空搜索与筛选"
        @action="store.resetFilters()"
      />

      <!-- 虚拟滚动条容器 (@tanstack/vue-virtual) -->
      <div
        v-else
        ref="scrollParentRef"
        data-testid="affix-virtual-scroller"
        class="min-h-0 flex-1 overflow-y-auto rounded-md border border-edge-subtle bg-surface-1"
      >
        <div
          class="relative w-full"
          :style="{ height: `${totalHeight}px` }"
        >
          <div
            v-for="vRow in virtualItems"
            :key="String(vRow.key)"
            :data-index="vRow.index"
            :class="[
              'absolute top-0 left-0 w-full border-b border-edge-subtle/70 px-3 py-2 transition-colors duration-120',
              isRowEnabled(store.activeItems[vRow.index])
                ? 'border-l-2 border-l-edge-gold-bright bg-brand-gold-soft/35 hover:bg-brand-gold-soft/50'
                : 'hover:bg-surface-2/60',
            ]"
            :style="{
              height: `${vRow.size}px`,
              transform: `translateY(${vRow.start}px)`,
            }"
          >
            <!-- 1) 词缀行 -->
            <template v-if="store.category === 'affix'">
              <div
                v-if="asAffix(store.activeItems[vRow.index])"
                class="flex h-full flex-col justify-between gap-1.5"
              >
                <div class="flex items-start justify-between gap-2">
                  <div class="flex min-w-0 items-center gap-2">
                    <img
                      :src="
                        asAffix(store.activeItems[vRow.index]).isSeasonalCharm
                          ? getStaticIconUrl('seasonal_icon.png')
                          : asAffix(store.activeItems[vRow.index]).isTempering
                            ? getStaticIconUrl('affix_tempered.png')
                            : getStaticIconUrl('mainhand_icon.png')
                      "
                      alt="词缀"
                      class="h-4 w-4 shrink-0 object-contain"
                    />
                    <span class="truncate text-[13px] leading-[20px] font-medium text-ink-primary" :title="asAffix(store.activeItems[vRow.index]).description">
                      {{ asAffix(store.activeItems[vRow.index]).description }}
                    </span>
                    <AppBadge v-if="asAffix(store.activeItems[vRow.index]).isSeasonalCharm" tone="gold" size="sm">
                      S16 护身符
                    </AppBadge>
                    <AppBadge v-if="asAffix(store.activeItems[vRow.index]).isTempering" tone="info" size="sm">
                      <Flame class="mr-0.5 h-3 w-3 text-d4-tempered" />
                      回火
                    </AppBadge>
                    <AppBadge v-if="asAffix(store.activeItems[vRow.index]).isClassSpecific" tone="gold" size="sm">
                      专属
                    </AppBadge>
                  </div>

                  <div class="flex shrink-0 items-center gap-1.5">
                    <div class="hidden items-center gap-0.5 sm:flex" title="可用职业标记">
                      <img
                        v-for="clsIdx in asAffix(store.activeItems[vRow.index]).allowedClasses"
                        :key="clsIdx"
                        :src="getClassIconUrl(CLASS_META[clsIdx]?.key)"
                        :alt="CLASS_META[clsIdx]?.name"
                        :title="CLASS_META[clsIdx]?.name"
                        class="h-3.5 w-3.5 object-contain"
                      />
                    </div>

                    <template v-if="store.affixRuleMap.get(asAffix(store.activeItems[vRow.index]).id)?.length">
                      <button
                        type="button"
                        title="点击切换高亮色"
                        :class="[
                          'inline-flex h-5 items-center gap-1 rounded-sm border px-1.5 text-[11px] leading-[15px] cursor-pointer',
                          getRuleColorOption(getPrimaryColorKey('affix', asAffix(store.activeItems[vRow.index]).id)).badgeClass,
                        ]"
                        @click="handleCycleColor('affix', asAffix(store.activeItems[vRow.index]).id)"
                      >
                        <span :class="['h-2 w-2 rounded-full', getRuleColorOption(getPrimaryColorKey('affix', asAffix(store.activeItems[vRow.index]).id)).dotClass]" />
                        <span>{{ getRuleColorOption(getPrimaryColorKey('affix', asAffix(store.activeItems[vRow.index]).id)).label }}</span>
                      </button>

                      <button
                        type="button"
                        :class="[
                          'rounded-sm border px-1.5 py-0.5 text-[11px] leading-[15px] cursor-pointer',
                          store.affixRuleMap.get(asAffix(store.activeItems[vRow.index]).id)?.[0].isGreater
                            ? 'border-d4-greater bg-brand-crimson/25 text-ink-gold'
                            : 'border-edge-subtle bg-surface-2 text-ink-muted hover:text-ink-primary',
                        ]"
                        @click="
                          handleToggleAffixFlag(
                            asAffix(store.activeItems[vRow.index]).id,
                            'isGreater',
                            !store.affixRuleMap.get(asAffix(store.activeItems[vRow.index]).id)?.[0].isGreater,
                          )
                        "
                      >
                        太古
                      </button>
                    </template>
                  </div>
                </div>

                <!-- 10 部位矩阵勾选 -->
                <div class="flex flex-wrap items-center gap-1">
                  <button
                    v-for="slot in store.catalog?.slots ?? []"
                    :key="slot.key"
                    type="button"
                    :data-slot="slot.key"
                    :title="`${slot.label} · 点击切换该部位是否标框`"
                    :class="[
                      'h-[22px] min-w-[26px] rounded-sm border px-1 text-[11px] leading-[15px] font-medium transition-colors duration-120 cursor-pointer',
                      getAffixSlotRule(asAffix(store.activeItems[vRow.index]).id, slot.key)
                        ? getRuleColorOption(getAffixSlotRule(asAffix(store.activeItems[vRow.index]).id, slot.key)?.colorKey).slotActiveClass
                        : (asAffix(store.activeItems[vRow.index]).allowedSlots.length === 0 || asAffix(store.activeItems[vRow.index]).allowedSlots.includes(slot.key))
                          ? 'border-edge-subtle bg-surface-2 text-ink-secondary hover:border-edge-strong hover:text-ink-primary'
                          : 'border-edge-subtle/40 bg-surface-0/50 text-ink-muted/45 hover:text-ink-muted',
                    ]"
                    @click="handleAffixSlotClick(asAffix(store.activeItems[vRow.index]), slot.key)"
                  >
                    {{ slot.shortLabel }}
                  </button>
                </div>
              </div>
            </template>

            <!-- 2) 威能行 -->
            <template v-else-if="store.category === 'aspect'">
              <div
                v-if="asAspect(store.activeItems[vRow.index])"
                class="flex h-full flex-col justify-between gap-1"
              >
                <div class="flex items-start justify-between gap-2">
                  <div class="flex min-w-0 flex-1 items-start gap-2">
                    <img
                      :src="asAspect(store.activeItems[vRow.index]).iconUrl || getStaticIconUrl('aspect_icon.png')"
                      :alt="asAspect(store.activeItems[vRow.index]).name"
                      class="mt-0.5 h-6 w-6 shrink-0 rounded-sm border border-rarity-legendary/45 bg-surface-0 object-contain p-0.5"
                    />
                    <div class="min-w-0 flex-1">
                      <div class="flex items-center gap-2">
                        <span class="truncate text-[13px] leading-[20px] font-semibold text-rarity-legendary">
                          {{ asAspect(store.activeItems[vRow.index]).name }}
                        </span>
                        <AppBadge v-if="asAspect(store.activeItems[vRow.index]).category" tone="neutral" size="sm">
                          {{ asAspect(store.activeItems[vRow.index]).category }}
                        </AppBadge>
                      </div>
                      <p class="truncate text-[12px] leading-[18px] text-ink-secondary" :title="asAspect(store.activeItems[vRow.index]).description">
                        {{ asAspect(store.activeItems[vRow.index]).description }}
                      </p>
                    </div>
                  </div>

                  <button
                    v-if="store.aspectRuleMap.get(asAspect(store.activeItems[vRow.index]).id)?.length"
                    type="button"
                    :class="[
                      'inline-flex h-5 shrink-0 items-center gap-1 rounded-sm border px-1.5 text-[11px] leading-[15px] cursor-pointer',
                      getRuleColorOption(getPrimaryColorKey('aspect', asAspect(store.activeItems[vRow.index]).id)).badgeClass,
                    ]"
                    @click="handleCycleColor('aspect', asAspect(store.activeItems[vRow.index]).id)"
                  >
                    <span :class="['h-2 w-2 rounded-full', getRuleColorOption(getPrimaryColorKey('aspect', asAspect(store.activeItems[vRow.index]).id)).dotClass]" />
                    <span>{{ getRuleColorOption(getPrimaryColorKey('aspect', asAspect(store.activeItems[vRow.index]).id)).label }}</span>
                  </button>
                </div>

                <div class="flex flex-wrap items-center gap-1">
                  <button
                    v-for="slot in store.catalog?.slots ?? []"
                    :key="slot.key"
                    type="button"
                    :class="[
                      'h-[22px] min-w-[26px] rounded-sm border px-1 text-[11px] leading-[15px] font-medium transition-colors duration-120 cursor-pointer',
                      getAspectSlotRule(asAspect(store.activeItems[vRow.index]).id, slot.key)
                        ? getRuleColorOption(getAspectSlotRule(asAspect(store.activeItems[vRow.index]).id, slot.key)?.colorKey).slotActiveClass
                        : (asAspect(store.activeItems[vRow.index]).allowedSlots.length === 0 || asAspect(store.activeItems[vRow.index]).allowedSlots.includes(slot.key))
                          ? 'border-edge-subtle bg-surface-2 text-ink-secondary hover:border-edge-strong hover:text-ink-primary'
                          : 'border-edge-subtle/40 bg-surface-0/50 text-ink-muted/45',
                    ]"
                    @click="handleAspectSlotClick(asAspect(store.activeItems[vRow.index]), slot.key)"
                  >
                    {{ slot.shortLabel }}
                  </button>
                </div>
              </div>
            </template>

            <!-- 3) 暗金行 -->
            <template v-else-if="store.category === 'unique'">
              <div
                v-if="asUnique(store.activeItems[vRow.index])"
                class="flex h-full items-center justify-between gap-3"
              >
                <div class="flex min-w-0 flex-1 items-center gap-2.5">
                  <img
                    :src="asUnique(store.activeItems[vRow.index]).iconUrl || getStaticIconUrl('unique_icon.png')"
                    :alt="asUnique(store.activeItems[vRow.index]).name"
                    class="h-9 w-9 shrink-0 rounded-sm border border-rarity-unique/60 bg-surface-0 object-contain p-0.5"
                  />
                  <div class="min-w-0 flex-1">
                    <div class="flex items-center gap-2">
                      <span
                        :class="[
                          'truncate text-[14px] leading-[20px] font-semibold',
                          asUnique(store.activeItems[vRow.index]).magicType === 4
                            ? 'text-rarity-mythic'
                            : 'text-rarity-unique',
                        ]"
                      >
                        {{ asUnique(store.activeItems[vRow.index]).name }}
                      </span>
                      <AppBadge v-if="asUnique(store.activeItems[vRow.index]).magicType === 4" tone="warning" size="sm">
                        神话太古
                      </AppBadge>
                    </div>
                    <p class="mt-0.5 line-clamp-2 text-[12px] leading-[18px] text-ink-secondary" :title="asUnique(store.activeItems[vRow.index]).description">
                      {{ asUnique(store.activeItems[vRow.index]).description }}
                    </p>
                  </div>
                </div>

                <div class="flex shrink-0 items-center gap-1.5">
                  <button
                    v-if="store.uniqueRuleMap.has(asUnique(store.activeItems[vRow.index]).id)"
                    type="button"
                    :class="[
                      'inline-flex h-6 items-center gap-1 rounded-sm border px-2 text-[11px] leading-[15px] cursor-pointer',
                      getRuleColorOption(getPrimaryColorKey('unique', asUnique(store.activeItems[vRow.index]).id)).badgeClass,
                    ]"
                    @click="handleCycleColor('unique', asUnique(store.activeItems[vRow.index]).id)"
                  >
                    <span :class="['h-2 w-2 rounded-full', getRuleColorOption(getPrimaryColorKey('unique', asUnique(store.activeItems[vRow.index]).id)).dotClass]" />
                    <span>{{ getRuleColorOption(getPrimaryColorKey('unique', asUnique(store.activeItems[vRow.index]).id)).label }}</span>
                  </button>

                  <AppButton
                    :variant="store.uniqueRuleMap.has(asUnique(store.activeItems[vRow.index]).id) ? 'primary' : 'secondary'"
                    size="sm"
                    @click="handleToggleSimple('unique', asUnique(store.activeItems[vRow.index]).id)"
                  >
                    <Check v-if="store.uniqueRuleMap.has(asUnique(store.activeItems[vRow.index]).id)" class="h-3.5 w-3.5" />
                    <Filter v-else class="h-3.5 w-3.5" />
                    {{ store.uniqueRuleMap.has(asUnique(store.activeItems[vRow.index]).id) ? '已启用' : '启用高亮' }}
                  </AppButton>
                </div>
              </div>
            </template>

            <!-- 4) 噩梦徽记行 -->
            <template v-else-if="store.category === 'sigil'">
              <div
                v-if="asSigil(store.activeItems[vRow.index])"
                class="flex h-full items-center justify-between gap-3"
              >
                <div class="flex min-w-0 flex-1 items-center gap-2.5">
                  <img
                    :src="asSigil(store.activeItems[vRow.index]).iconUrl || getStaticIconUrl('sigil_icon.png')"
                    :alt="asSigil(store.activeItems[vRow.index]).name"
                    class="h-7 w-7 shrink-0 rounded-sm border border-edge-subtle bg-surface-0 object-contain p-0.5"
                  />
                  <div class="min-w-0 flex-1">
                    <div class="flex items-center gap-2">
                      <span class="truncate text-[13px] leading-[20px] font-semibold text-ink-primary">
                        {{ asSigil(store.activeItems[vRow.index]).name }}
                      </span>
                      <AppBadge v-if="asSigil(store.activeItems[vRow.index]).isSeasonal" tone="gold" size="sm">
                        <Sparkles class="mr-0.5 h-3 w-3" />
                        赛季
                      </AppBadge>
                      <span v-if="asSigil(store.activeItems[vRow.index]).zone" class="text-[11px] leading-[15px] text-ink-muted">
                        {{ asSigil(store.activeItems[vRow.index]).zone }}
                      </span>
                    </div>
                    <p class="truncate text-[12px] leading-[18px] text-ink-secondary">
                      {{ asSigil(store.activeItems[vRow.index]).description }}
                    </p>
                  </div>
                </div>

                <div class="flex shrink-0 items-center gap-1.5">
                  <select
                    :value="asSigil(store.activeItems[vRow.index]).tier"
                    class="h-[28px] rounded-sm border border-edge-strong bg-surface-2 px-1.5 text-[12px] leading-[18px] text-ink-gold focus:border-edge-gold focus:outline-none"
                    @change="handleSigilTierChange(asSigil(store.activeItems[vRow.index]), ($event.target as HTMLSelectElement).value)"
                  >
                    <option v-for="t in ['S', 'A', 'B', 'C', 'D', 'F']" :key="t" :value="t">
                      {{ t }} 级
                    </option>
                  </select>

                  <AppButton
                    :variant="store.sigilRuleMap.has(asSigil(store.activeItems[vRow.index]).id) ? 'primary' : 'secondary'"
                    size="sm"
                    @click="handleToggleSimple('sigil', asSigil(store.activeItems[vRow.index]).id)"
                  >
                    {{ store.sigilRuleMap.has(asSigil(store.activeItems[vRow.index]).id) ? '已勾选' : '勾选' }}
                  </AppButton>
                </div>
              </div>
            </template>

            <!-- 5) 符文行 -->
            <template v-else>
              <div
                v-if="asRune(store.activeItems[vRow.index])"
                class="flex h-full items-center justify-between gap-3"
              >
                <div class="flex min-w-0 flex-1 items-center gap-2.5">
                  <img
                    :src="asRune(store.activeItems[vRow.index]).iconUrl || getRuneTypeIconUrl(asRune(store.activeItems[vRow.index]).runeType)"
                    :alt="asRune(store.activeItems[vRow.index]).name"
                    class="h-7 w-7 shrink-0 rounded-sm border border-edge-subtle bg-surface-0 object-contain p-0.5"
                  />
                  <div class="min-w-0 flex-1">
                    <div class="flex items-center gap-2">
                      <span class="truncate text-[13px] leading-[20px] font-semibold text-ink-gold">
                        {{ asRune(store.activeItems[vRow.index]).name }}
                      </span>
                      <AppBadge
                        v-if="asRune(store.activeItems[vRow.index]).runeType"
                        :tone="asRune(store.activeItems[vRow.index]).runeType === '仪式' ? 'gold' : 'info'"
                        size="sm"
                      >
                        {{ asRune(store.activeItems[vRow.index]).runeType }}
                      </AppBadge>
                    </div>
                    <p class="truncate text-[12px] leading-[18px] text-ink-secondary">
                      {{ asRune(store.activeItems[vRow.index]).description }}
                    </p>
                  </div>

                  <div class="flex shrink-0 items-center gap-1.5">
                    <button
                      v-if="store.runeRuleMap.has(asRune(store.activeItems[vRow.index]).id)"
                      type="button"
                      :class="[
                        'inline-flex h-6 items-center gap-1 rounded-sm border px-2 text-[11px] leading-[15px] cursor-pointer',
                        getRuleColorOption(getPrimaryColorKey('rune', asRune(store.activeItems[vRow.index]).id)).badgeClass,
                      ]"
                      @click="handleCycleColor('rune', asRune(store.activeItems[vRow.index]).id)"
                    >
                      <span :class="['h-2 w-2 rounded-full', getRuleColorOption(getPrimaryColorKey('rune', asRune(store.activeItems[vRow.index]).id)).dotClass]" />
                      <span>{{ getRuleColorOption(getPrimaryColorKey('rune', asRune(store.activeItems[vRow.index]).id)).label }}</span>
                    </button>

                    <AppButton
                      :variant="store.runeRuleMap.has(asRune(store.activeItems[vRow.index]).id) ? 'primary' : 'secondary'"
                      size="sm"
                      @click="handleToggleSimple('rune', asRune(store.activeItems[vRow.index]).id)"
                    >
                      {{ store.runeRuleMap.has(asRune(store.activeItems[vRow.index]).id) ? '已启用' : '启用高亮' }}
                    </AppButton>
                  </div>
                </div>
              </div>
            </template>
          </div>
        </div>
      </div>
    </section>

    <EnchantPoolDrawer />
  </div>
</template>
