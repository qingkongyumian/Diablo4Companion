<script setup lang="ts">
import { computed, ref } from 'vue';
import { Flame, Plus, Sparkles } from 'lucide-vue-next';
import {
  AppBadge,
  AppButton,
  AppDrawer,
  AppEmptyState,
  AppSearchInput,
  AppSelect,
  AppSkeleton,
  AppTabs,
  type SelectOption,
  type TabItem,
} from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { CLASS_META } from '@/lib/ruleColors';
import { useAffixesStore } from '@/stores/affixes';
import type { EnchantAffixEntryDto } from '@/api/types';

const store = useAffixesStore();
const toast = useToast();

const poolTab = ref<'enchant' | 'temper'>('enchant');

const slotOptions = computed<SelectOption[]>(() =>
  (store.catalog?.slots ?? []).map((s) => ({
    value: s.key,
    label: s.label,
  })),
);

const classOptions = computed<SelectOption[]>(() => [
  { value: '-1', label: '全职业通用' },
  ...CLASS_META.map((c) => ({
    value: String(c.index),
    label: c.name,
  })),
]);

const poolTabs = computed<TabItem[]>(() => [
  {
    value: 'enchant',
    label: '秘术师附魔池',
    badge: store.enchantResult?.enchantableAffixes.length ?? 0,
  },
  {
    value: 'temper',
    label: '铁匠回火池',
    badge: store.enchantResult?.temperingAffixes.length ?? 0,
  },
]);

interface PoolGroup {
  groupName: string;
  entries: EnchantAffixEntryDto[];
}

const groupedEntries = computed<PoolGroup[]>(() => {
  const res = store.enchantResult;
  if (!res) return [];
  const source = poolTab.value === 'enchant' ? res.enchantableAffixes : res.temperingAffixes;
  const map = new Map<string, EnchantAffixEntryDto[]>();
  for (const item of source) {
    const existing = map.get(item.exclusionGroup);
    if (existing) existing.push(item);
    else map.set(item.exclusionGroup, [item]);
  }
  return Array.from(map.entries()).map(([groupName, entries]) => ({
    groupName,
    entries,
  }));
});

function isSelectedInSlot(idName: string, isTempering: boolean): boolean {
  const list = store.affixRuleMap.get(idName);
  if (!list) return false;
  return list.some(
    (r) =>
      r.type === store.enchantSlotKey &&
      r.isTempered === isTempering,
  );
}

async function handleSlotChange(val: string) {
  store.enchantSlotKey = val;
  await store.loadEnchantPool();
}

async function handleClassChange(val: string) {
  store.enchantClassIndex = Number(val);
  await store.loadEnchantPool();
}

async function handleQuerySearch(val: string) {
  store.enchantQuery = val;
  await store.loadEnchantPool();
}

async function addFromPool(entry: EnchantAffixEntryDto) {
  const enabled = !isSelectedInSlot(entry.idName, entry.isTempering);
  await store.toggleSlotMatrix({
    category: 'affix',
    id: entry.idName,
    type: store.enchantSlotKey,
    enabled,
    isTempered: entry.isTempering,
  });
  const slotLabel = store.catalog?.slots.find((s) => s.key === store.enchantSlotKey)?.label ?? store.enchantSlotKey;
  toast.success(
    enabled
      ? `已将「${entry.description}」加入${slotLabel}过滤规则`
      : `已从${slotLabel}过滤规则移除`,
  );
}
</script>

<template>
  <AppDrawer
    :open="store.enchantPoolOpen"
    width="480"
    title="秘术师附魔 / 回火词缀池"
    subtitle="按装备部位与职业实时查询洗词缀候选池与互斥组，一键加入当前方案"
    @update:open="store.enchantPoolOpen = $event"
  >
    <div class="space-y-3">
      <!-- 部位与职业选择 -->
      <div class="grid grid-cols-2 gap-2">
        <div>
          <label class="mb-1 block text-[11px] leading-[15px] text-ink-muted">装备部位</label>
          <AppSelect
            :model-value="store.enchantSlotKey"
            :options="slotOptions"
            @update:model-value="handleSlotChange"
          />
        </div>
        <div>
          <label class="mb-1 block text-[11px] leading-[15px] text-ink-muted">职业限定</label>
          <AppSelect
            :model-value="String(store.enchantClassIndex)"
            :options="classOptions"
            @update:model-value="handleClassChange"
          />
        </div>
      </div>

      <AppSearchInput
        :model-value="store.enchantQuery"
        placeholder="搜索候选池词缀关键字..."
        shortcut-hint=""
        @search="handleQuerySearch"
      />

      <!-- KPI 统计条 -->
      <div
        v-if="store.enchantResult"
        class="grid grid-cols-3 gap-2 rounded-md border border-edge-subtle bg-surface-2 p-2.5 text-center"
      >
        <div>
          <p class="text-[11px] leading-[15px] text-ink-muted">附魔候选数</p>
          <p class="mt-0.5 text-[15px] leading-[20px] font-bold text-ink-primary tabular-nums">
            {{ store.enchantResult.enchantableAffixes.length }}
          </p>
        </div>
        <div class="border-x border-edge-subtle">
          <p class="text-[11px] leading-[15px] text-ink-muted">单次洗出估值</p>
          <p class="mt-0.5 text-[15px] leading-[20px] font-bold text-ink-gold tabular-nums">
            {{ store.enchantResult.approximatePerRollChancePercent.toFixed(1) }}%
          </p>
        </div>
        <div>
          <p class="text-[11px] leading-[15px] text-ink-muted">回火候选数</p>
          <p class="mt-0.5 text-[15px] leading-[20px] font-bold text-d4-tempered tabular-nums">
            {{ store.enchantResult.temperingAffixes.length }}
          </p>
        </div>
      </div>

      <AppTabs v-model="poolTab" :items="poolTabs" variant="segmented" />

      <div v-if="store.enchantPoolLoading" class="space-y-2">
        <AppSkeleton class="h-[48px]" />
        <AppSkeleton class="h-[48px]" />
        <AppSkeleton class="h-[48px]" />
      </div>

      <AppEmptyState
        v-else-if="groupedEntries.length === 0"
        title="该条件下无匹配词缀"
        description="请尝试切换装备部位、职业或清空搜索词。"
      />

      <div v-else class="space-y-3">
        <div
          v-for="group in groupedEntries"
          :key="group.groupName"
          class="space-y-1.5"
        >
          <div class="flex items-center justify-between border-b border-edge-subtle pb-1">
            <span class="text-[12px] leading-[18px] font-semibold text-ink-bronze">
              {{ group.groupName }}
            </span>
            <span class="text-[11px] leading-[15px] tabular-nums text-ink-muted">
              {{ group.entries.length }} 条
            </span>
          </div>

          <div
            v-for="entry in group.entries"
            :key="`${entry.idName}-${entry.isTempering}`"
            class="flex items-center justify-between gap-2 rounded-sm bg-surface-2/80 px-2.5 py-2"
          >
            <div class="min-w-0 flex-1">
              <p class="text-[13px] leading-[20px] text-ink-primary">
                {{ entry.description }}
              </p>
              <div class="mt-0.5 flex flex-wrap items-center gap-1.5">
                <AppBadge v-if="entry.isTempering" tone="info" size="sm">
                  <Flame class="mr-0.5 h-3 w-3 text-d4-tempered" />
                  回火
                </AppBadge>
                <AppBadge v-if="entry.isClassSpecific" tone="gold" size="sm">
                  <Sparkles class="mr-0.5 h-3 w-3" />
                  职业专属
                </AppBadge>
              </div>
            </div>

            <AppButton
              :variant="isSelectedInSlot(entry.idName, entry.isTempering) ? 'secondary' : 'ghost'"
              size="sm"
              @click="addFromPool(entry)"
            >
              <Plus class="h-3.5 w-3.5" />
              {{ isSelectedInSlot(entry.idName, entry.isTempering) ? '已添加' : '加入' }}
            </AppButton>
          </div>
        </div>
      </div>
    </div>
  </AppDrawer>
</template>
