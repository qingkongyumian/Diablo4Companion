<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { Shield, Swords } from 'lucide-vue-next';
import type { MercenarySectionDto, WarPlanSectionDto } from '@/api/types';
import { D4WarPlanCanvas } from '@/components/d4';
import { AppBadge, AppCard, AppEmptyState } from '@/components/ui';
import { cn } from '@/lib/cn';

interface Props {
  warPlan: WarPlanSectionDto;
  mercenary?: MercenarySectionDto | null;
}

const props = withDefaults(defineProps<Props>(), {
  mercenary: null,
});

const emit = defineEmits<{
  saveProgress: [payload: { treeKey: string; history: number[] }];
}>();

const selectedTreeKey = ref('');

watch(
  () => props.warPlan.trees,
  (trees) => {
    if (!trees.length) {
      selectedTreeKey.value = '';
      return;
    }
    if (!trees.some((t) => t.key === selectedTreeKey.value)) {
      const firstAllocated = trees.find((t) => t.allocatedPoints > 0) ?? trees[0];
      selectedTreeKey.value = firstAllocated?.key ?? '';
    }
  },
  { immediate: true },
);

const activeTree = computed(
  () => props.warPlan.trees.find((t) => t.key === selectedTreeKey.value) ?? props.warPlan.trees[0] ?? null,
);

function handleToggleNode(nodeId: number) {
  const tree = activeTree.value;
  if (!tree) return;
  const current = [...tree.userHistory];
  const node = tree.nodes.find((n) => n.id === nodeId);
  if (!node || node.isRoot || node.maxRanks < 1) return;
  const maxRanks = node.maxRanks;
  const count = current.filter((id) => id === nodeId).length;

  let next: number[];
  if (count >= maxRanks) {
    next = current.filter((id) => id !== nodeId);
  } else {
    if (tree.budget > 0 && current.length >= tree.budget) return;
    next = [...current, nodeId];
  }
  emit('saveProgress', { treeKey: tree.key, history: next });
}
</script>

<template>
  <div v-if="warPlan.trees.length === 0">
    <AppEmptyState
      title="暂未加载战争计划树"
      description="正在后台同步 S16 战争计划词典，稍后刷新即可查看 9 棵完整天赋树。"
      :icon="Swords"
    />
  </div>

  <div v-else class="space-y-3">
    <div
      v-if="warPlan.isFallbackPeer"
      class="flex items-center justify-between rounded-md border border-edge-gold/60 bg-brand-gold-soft px-3 py-2 text-[12px] leading-[18px] text-ink-gold"
    >
      <span>当前变体未单独配置战争计划，已自动关联同构筑参考方案「{{ warPlan.sourceVariantName }}」。</span>
      <AppBadge tone="gold" size="sm">参考关联</AppBadge>
    </div>

    <!-- 雇佣兵与援兵协同配置卡 -->
    <AppCard v-if="mercenary" variant="panel" padding="sm" class="space-y-2.5">
      <header class="flex flex-wrap items-center justify-between gap-2">
        <div class="flex items-center gap-2">
          <Shield class="h-4 w-4 text-ink-gold" />
          <h2 class="text-[14px] leading-[20px] font-semibold text-ink-gold">雇佣兵与援兵协同</h2>
        </div>
        <AppBadge tone="gold" size="sm">{{ mercenary.opportunityText }}</AppBadge>
      </header>

      <div class="grid grid-cols-1 gap-2.5 md:grid-cols-2">
        <div class="rounded-sm border border-edge-gold/55 bg-surface-2 px-3 py-2">
          <p class="text-[11px] leading-[15px] text-ink-bronze">主力雇佣兵</p>
          <p class="text-[13px] leading-[20px] font-semibold text-ink-primary">{{ mercenary.primaryName }}</p>
          <div v-if="mercenary.spentSkills.length > 0" class="mt-1.5 flex flex-wrap gap-1.5">
            <AppBadge v-for="(sk, si) in mercenary.spentSkills" :key="si" tone="neutral" size="sm">
              {{ sk.replace(/^passive([A-Z]\d+)$/, '被动节点 $1') }}
            </AppBadge>
          </div>
        </div>

        <div class="rounded-sm border border-edge-subtle bg-surface-2 px-3 py-2">
          <p class="text-[11px] leading-[15px] text-ink-bronze">援兵 & 触发条件</p>
          <p class="text-[13px] leading-[20px] font-semibold text-ink-primary">
            {{ mercenary.reinforcementName }} · {{ mercenary.reinforcementSkillName }}
          </p>
          <p class="mt-1 text-[12px] leading-[18px] text-status-info">
            触发时机：{{ mercenary.opportunityText }}
          </p>
        </div>
      </div>
    </AppCard>

    <div class="grid grid-cols-[192px_minmax(0,1fr)] gap-3 xl:grid-cols-[240px_minmax(0,1fr)]">
      <!-- 9 树目录与点数进度条 -->
      <AppCard variant="panel" padding="sm" class="max-h-[clamp(360px,calc(100dvh-235px),720px)] space-y-1.5 overflow-y-auto">
        <header class="flex items-center justify-between px-1 pb-1">
          <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">9 大玩法树</h2>
          <AppBadge tone="neutral" size="sm">{{ warPlan.trees.length }} 树</AppBadge>
        </header>

        <button
          v-for="tree in warPlan.trees"
          :key="tree.key"
          type="button"
          :class="
            cn(
              'flex w-full flex-col gap-1.5 rounded-sm border p-2.5 text-left transition-colors duration-120 cursor-pointer',
              activeTree?.key === tree.key
                ? 'border-edge-gold-bright bg-brand-gold-soft'
                : 'border-edge-subtle bg-surface-2 hover:border-edge-gold hover:bg-surface-3',
            )
          "
          @click="selectedTreeKey = tree.key"
        >
          <div class="flex items-center justify-between gap-2">
            <span
              :class="
                cn(
                  'truncate text-[13px] leading-[20px] font-medium',
                  activeTree?.key === tree.key ? 'text-ink-gold' : 'text-ink-primary',
                )
              "
            >
              {{ tree.name }}
            </span>
            <span class="shrink-0 text-[11px] leading-[15px] font-semibold tabular-nums text-ink-secondary">
              {{ tree.allocatedPoints }}/{{ tree.budget }}
            </span>
          </div>

          <div class="h-1.5 w-full overflow-hidden rounded-full bg-surface-0">
            <div
              class="h-full rounded-full bg-ink-gold transition-[width] duration-160"
              :style="{ width: `${Math.min(100, Math.round((tree.allocatedPoints / Math.max(1, tree.budget)) * 100))}%` }"
            />
          </div>
        </button>
      </AppCard>

      <!-- 右侧交互连线画布 -->
      <div class="h-[clamp(360px,calc(100dvh-235px),720px)]">
        <D4WarPlanCanvas :tree="activeTree" @toggle-node="handleToggleNode" @undo="emit('saveProgress', { treeKey: $event.key, history: $event.userHistory.slice(0, -1) })" />
      </div>
    </div>
  </div>
</template>
