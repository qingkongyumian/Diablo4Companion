<script setup lang="ts">
import { computed, ref } from 'vue';
import { Minus, Plus } from 'lucide-vue-next';
import { AppBadge, AppButton, AppDrawer, AppSearchInput } from '@/components/ui';
import { useToolsStore } from '@/stores/tools';

const tools = useToolsStore();
const query = ref('');

const filteredEntries = computed(() => {
  const list = tools.runesReport?.entries ?? [];
  const q = query.value.trim().toLowerCase();
  if (!q) return list;
  return list.filter(
    (e) =>
      e.displayName.toLowerCase().includes(q) ||
      e.dispositionLabel.toLowerCase().includes(q) ||
      e.adviceText.toLowerCase().includes(q),
  );
});

function dispositionTone(disposition: string): 'gold' | 'danger' | 'warning' | 'success' {
  if (disposition === 'KeepForActiveBuild') return 'gold';
  if (disposition === 'MissingTarget') return 'danger';
  if (disposition === 'KeepMetaRuneword') return 'warning';
  return 'success';
}
</script>

<template>
  <AppDrawer
    :open="tools.activeDrawer === 'runes'"
    width="480"
    title="符文之语缺口与 3 合 1 扫描"
    subtitle="联动当前启用 BD 标记刚需符文与全职业热门高价符文，避免手抖合掉极品"
    @update:open="!$event && tools.closeDrawer()"
  >
    <div v-if="tools.runesReport" class="space-y-3">
      <!-- KPI 概览 -->
      <div class="grid grid-cols-3 gap-2 rounded-md border border-edge-subtle bg-surface-2 p-2.5 text-center">
        <div>
          <p class="text-[11px] leading-[15px] text-ink-muted">BD 已备齐 / 需求</p>
          <p class="mt-0.5 text-[15px] leading-[20px] font-bold text-ink-gold tabular-nums">
            {{ tools.runesReport.ownedTrackedRunes }} / {{ tools.runesReport.totalTrackedRunes }}
          </p>
        </div>
        <div class="border-x border-edge-subtle">
          <p class="text-[11px] leading-[15px] text-ink-muted">仍缺核心符文</p>
          <p class="mt-0.5 text-[15px] leading-[20px] font-bold text-status-danger tabular-nums">
            {{ tools.runesReport.missingTrackedRunes }}
          </p>
        </div>
        <div>
          <p class="text-[11px] leading-[15px] text-ink-muted">可安全 3 合 1</p>
          <p class="mt-0.5 text-[15px] leading-[20px] font-bold text-status-success tabular-nums">
            {{ tools.runesReport.threeToOneBatches }} 次 ({{ tools.runesReport.safeCraftableCopies }} 颗)
          </p>
        </div>
      </div>

      <AppSearchInput
        v-model="query"
        placeholder="搜索符文名、策略结论或用途..."
        shortcut-hint=""
      />

      <div class="space-y-2">
        <div
          v-for="entry in filteredEntries"
          :key="entry.runeId"
          class="flex items-center justify-between gap-2 rounded-md border border-edge-subtle bg-surface-1 p-2.5"
        >
          <div class="min-w-0 flex-1 space-y-1">
            <div class="flex flex-wrap items-center gap-1.5">
              <span class="text-[13px] leading-[20px] font-semibold text-ink-primary">
                {{ entry.displayName }}
              </span>
              <AppBadge tone="neutral" size="sm">{{ entry.roleTag }}</AppBadge>
              <AppBadge :tone="dispositionTone(entry.disposition)" size="sm">
                {{ entry.dispositionLabel }}
              </AppBadge>
            </div>
            <p class="text-[12px] leading-[18px] text-ink-secondary">
              {{ entry.adviceText }}
            </p>
          </div>

          <div class="flex shrink-0 items-center gap-1">
            <AppButton
              variant="icon"
              size="sm"
              tooltip="减少持有数量"
              :disabled="entry.ownedCount <= 0"
              @click="tools.setRuneOwnedCount(entry.runeId, Math.max(0, entry.ownedCount - 1))"
            >
              <Minus class="h-3.5 w-3.5" />
            </AppButton>
            <span class="w-7 text-center font-mono text-[13px] leading-[20px] font-bold text-ink-primary tabular-nums">
              {{ entry.ownedCount }}
            </span>
            <AppButton
              variant="icon"
              size="sm"
              tooltip="增加持有数量"
              @click="tools.setRuneOwnedCount(entry.runeId, entry.ownedCount + 1)"
            >
              <Plus class="h-3.5 w-3.5" />
            </AppButton>
          </div>
        </div>
      </div>
    </div>
  </AppDrawer>
</template>
