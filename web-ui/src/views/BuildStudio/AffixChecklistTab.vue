<script setup lang="ts">
import { computed, ref } from 'vue';
import { Filter } from 'lucide-vue-next';
import type { StudioSlotDto } from '@/api/types';
import { D4AffixRow } from '@/components/d4';
import { AppBadge, AppCard, AppEmptyState, AppSearchInput } from '@/components/ui';
import { cn } from '@/lib/cn';
import { getSlotIconUrl, getStaticIconUrl } from '@/lib/staticAssets';

interface Props {
  slots: StudioSlotDto[];
}

const props = defineProps<Props>();

const emit = defineEmits<{
  openSlot: [slotKey: string];
}>();

const searchRef = ref<InstanceType<typeof AppSearchInput> | null>(null);
const query = ref('');
const filterMode = ref<'all' | 'missing' | 'greater' | 'tempered'>('all');

const filterButtons: { key: 'all' | 'missing' | 'greater' | 'tempered'; label: string }[] = [
  { key: 'all', label: '全部词缀' },
  { key: 'missing', label: '仅看缺口' },
  { key: 'greater', label: '仅看太古' },
  { key: 'tempered', label: '仅看回火' },
];

const filteredSlots = computed(() => {
  const q = query.value.trim().toLowerCase();
  return props.slots
    .map((slot) => {
      const affixes = slot.affixes.filter((aff) => {
        if (filterMode.value === 'missing' && !aff.missing) return false;
        if (filterMode.value === 'greater' && !aff.greater) return false;
        if (filterMode.value === 'tempered' && !aff.tempered) return false;
        if (q) {
          const hay = `${slot.slotDisplayName} ${slot.itemName} ${slot.aspectName} ${aff.label}`.toLowerCase();
          if (!hay.includes(q)) return false;
        }
        return true;
      });
      return { slot, affixes };
    })
    .filter((entry) => entry.affixes.length > 0);
});

defineExpose({
  focusSearch: () => searchRef.value?.focus(),
});
</script>

<template>
  <div class="space-y-4">
    <!-- 顶部检索与状态过滤栏 -->
    <AppCard variant="panel" padding="sm" class="flex flex-wrap items-center justify-between gap-3">
      <div class="w-full sm:w-[320px]">
        <AppSearchInput
          ref="searchRef"
          v-model="query"
          placeholder="搜索部位、威能或词缀..."
        />
      </div>

      <div class="flex flex-wrap items-center gap-1.5">
        <button
          v-for="btn in filterButtons"
          :key="btn.key"
          type="button"
          :class="
            cn(
              'rounded-sm border px-2.5 py-1 text-[12px] leading-[18px] font-medium transition-colors duration-120 cursor-pointer',
              filterMode === btn.key
                ? 'border-edge-gold-bright bg-brand-gold-soft text-ink-gold'
                : 'border-edge-subtle bg-surface-2 text-ink-secondary hover:border-edge-gold hover:text-ink-primary',
            )
          "
          @click="filterMode = btn.key"
        >
          {{ btn.label }}
        </button>
      </div>
    </AppCard>

    <AppEmptyState
      v-if="filteredSlots.length === 0"
      title="没有匹配的词缀条目"
      description="尝试清空搜索关键字或切换为「全部词缀」。"
      action-label="重置筛选"
      :icon="Filter"
      @action="query = ''; filterMode = 'all'"
    />

    <!-- 按部位分组流式卡片 -->
    <div v-else class="grid grid-cols-1 gap-3 md:grid-cols-2 xl:grid-cols-3">
      <AppCard
        v-for="{ slot, affixes } in filteredSlots"
        :key="slot.slotKey"
        variant="panel"
        padding="sm"
        class="space-y-2.5"
      >
        <header class="flex items-start justify-between gap-2 border-b border-edge-subtle pb-2">
          <div class="flex min-w-0 items-start gap-2">
            <img
              :src="slot.iconUrl || slot.slotIconUrl || getSlotIconUrl(slot.slotKey)"
              :alt="slot.slotDisplayName"
              class="mt-0.5 h-8 w-8 shrink-0 rounded-sm border border-edge-subtle bg-surface-0 object-contain p-0.5"
            />
            <div class="min-w-0">
              <div class="flex items-center gap-1.5">
                <span class="text-[12px] leading-[18px] font-semibold text-ink-bronze">
                  {{ slot.slotDisplayName }}
                </span>
                <span class="truncate text-[13px] leading-[20px] font-semibold text-ink-primary">
                  {{ slot.itemName }}
                </span>
              </div>
              <p v-if="slot.aspectName" class="flex items-center gap-1 truncate text-[11px] leading-[15px] text-rarity-legendary">
                <img
                  :src="slot.aspectIconUrl || getStaticIconUrl(slot.rarity === 'unique' || slot.rarity === 'mythic' ? 'unique_icon.png' : 'aspect_icon.png')"
                  alt="威能"
                  class="h-3.5 w-3.5 shrink-0 object-contain"
                />
                <span class="truncate">{{ slot.aspectName }}</span>
              </p>
            </div>
          </div>

          <button
            type="button"
            class="shrink-0 cursor-pointer"
            @click="emit('openSlot', slot.slotKey)"
          >
            <AppBadge
              :tone="
                slot.liveState === 'matched'
                  ? 'success'
                  : slot.liveState === 'partial'
                    ? 'info'
                    : slot.liveState === 'missing'
                      ? 'danger'
                      : 'neutral'
              "
              size="sm"
            >
              {{ slot.liveStatusLabel }} · {{ slot.liveMatchFraction }}
            </AppBadge>
          </button>
        </header>

        <div class="space-y-1">
          <D4AffixRow
            v-for="(aff, ai) in affixes"
            :key="ai"
            v-bind="aff"
          />
        </div>

        <div
          v-if="slot.horadricText || slot.transfiguredText"
          class="space-y-1 border-t border-edge-subtle pt-2"
        >
          <div
            v-if="slot.horadricText"
            class="flex items-center gap-1.5 rounded-sm border border-edge-gold/50 bg-brand-gold-soft px-2 py-1 text-[11px] leading-[15px] text-ink-gold"
          >
            <img
              :src="getStaticIconUrl('seasonal_icon.png')"
              alt="S16 护身符词条"
              class="h-3.5 w-3.5 shrink-0 object-contain"
            />
            <span class="truncate">S16 护身符词条：{{ slot.horadricText }}</span>
          </div>
          <div
            v-if="slot.transfiguredText"
            class="flex items-center gap-1.5 rounded-sm border border-d4-transfigured/40 bg-d4-transfigured/10 px-2 py-1 text-[11px] leading-[15px] text-d4-transfigured"
          >
            <img
              :src="getStaticIconUrl('aspect_seasonal.png')"
              alt="嬗变"
              class="h-3.5 w-3.5 shrink-0 object-contain"
            />
            <span class="truncate">{{ slot.transfiguredText }}</span>
          </div>
        </div>
      </AppCard>
    </div>
  </div>
</template>
