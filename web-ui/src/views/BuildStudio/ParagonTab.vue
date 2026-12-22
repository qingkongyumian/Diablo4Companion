<script setup lang="ts">
import { computed, nextTick, ref } from 'vue';
import { Check, Compass, Crosshair, RotateCw } from 'lucide-vue-next';
import type { ParagonKeyNodeDto, ParagonSectionDto } from '@/api/types';
import { D4ParagonCanvas } from '@/components/d4';
import { AppBadge, AppButton, AppCard, AppEmptyState } from '@/components/ui';
import { paragonProgress } from '@/lib/paragonPath';
import { cn } from '@/lib/cn';

interface Props {
  paragon: ParagonSectionDto;
  selectedBoardKey: string;
  checkedNodes: Record<string, boolean>;
}

const props = defineProps<Props>();

const emit = defineEmits<{
  'update:selectedBoardKey': [boardKey: string];
  toggleCheck: [payload: { boardKey: string; row: number; col: number }];
}>();

const canvasRef = ref<InstanceType<typeof D4ParagonCanvas> | null>(null);
const canvasMode = ref<'multi' | 'single'>('single');

const activeBoard = computed(
  () =>
    props.paragon.boards.find((b) => b.boardKey === props.selectedBoardKey) ??
    props.paragon.boards[0] ??
    null,
);

const progress = computed(() => paragonProgress(props.paragon.boards, props.checkedNodes));
const available = computed(() => new Set(progress.value.available.map(node => node.id)));

async function followNext(mark: boolean) {
  const step = progress.value.next;
  if (!step) return;
  if (mark) {
    emit('toggleCheck', { boardKey: step.boardKey, row: step.row, col: step.col });
    await nextTick();
  }
  const target = progress.value.next;
  if (!target) return;
  emit('update:selectedBoardKey', target.boardKey);
  await nextTick();
  canvasRef.value?.focusNode(target.boardKey, target.row, target.col);
}

function boardCheckedCount(boardKey: string): number {
  const board = props.paragon.boards.find(b => b.boardKey === boardKey);
  return board?.cells.filter(c => c.isActive && props.checkedNodes[`${boardKey}:${c.row}:${c.col}`]).length ?? 0;
}

const radiusStats = computed(() => {
  const b = activeBoard.value;
  if (!b) return { str: 0, int: 0, dex: 0, will: 0 };
  const sums = { str: 0, int: 0, dex: 0, will: 0 };
  for (const c of b.cells) {
    if (!c.isActive || !c.inGlyphRadius) continue;
    if (c.statType === 'str') sums.str += c.statAmount;
    if (c.statType === 'int') sums.int += c.statAmount;
    if (c.statType === 'dex') sums.dex += c.statAmount;
    if (c.statType === 'will') sums.will += c.statAmount;
  }
  return sums;
});

async function selectAndFocusBoard(boardKey: string) {
  emit('update:selectedBoardKey', boardKey);
  await nextTick();
  if (canvasMode.value === 'single') {
    canvasRef.value?.fitView(true);
    return;
  }
  const b = props.paragon.boards.find((item) => item.boardKey === boardKey);
  if (b) {
    canvasRef.value?.focusNode(b.boardKey, 10, 10);
  }
}

function focusKeyNode(node: ParagonKeyNodeDto) {
  if (!activeBoard.value) return;
  canvasRef.value?.focusNode(activeBoard.value.boardKey, node.row, node.col);
}
</script>

<template>
  <div v-if="paragon.boards.length === 0">
    <AppEmptyState
      title="暂无巅峰盘配置"
      description="当前方案没有巅峰盘数据，请切换到带有完整巅峰的阶段变体。"
      :icon="Compass"
    />
  </div>

  <div v-else class="grid grid-cols-[196px_minmax(0,1fr)] gap-3 xl:grid-cols-[212px_minmax(0,1fr)_248px]">
    <!-- 左栏：巅峰盘序列（含旋转角标与已点计数） -->
    <AppCard variant="panel" padding="sm" class="flex max-h-[calc(100dvh-220px)] xl:max-h-[calc(100dvh-180px)] flex-col gap-2 overflow-y-auto">
      <header class="flex items-center justify-between px-1">
        <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">巅峰盘序列</h2>
        <AppBadge tone="gold" size="sm">{{ paragon.totalActiveNodes }} 点</AppBadge>
      </header>

      <section class="space-y-1.5 px-1">
        <div class="flex justify-between text-[12px] text-ink-secondary">
          <span>跟点进度</span>
          <span class="text-ink-gold tabular-nums">{{ progress.done }} / {{ progress.total }}</span>
        </div>
        <div class="h-1 overflow-hidden rounded-sm bg-surface-3">
          <div class="h-full bg-edge-gold-bright" :style="{ width: (100 * progress.done / Math.max(1, progress.total)) + '%' }" />
        </div>
        <template v-if="progress.next">
          <p class="text-[12px] leading-[18px] text-ink-primary" aria-live="polite">
            第 {{ progress.next.index + 1 }} 盘 · {{ progress.next.name }}
            <span class="text-ink-muted">({{ progress.next.row }}, {{ progress.next.col }})</span>
          </p>
          <div class="flex gap-1">
            <AppButton size="sm" variant="secondary" @click="followNext(false)">定位</AppButton>
            <AppButton size="sm" variant="secondary" @click="followNext(true)">已点，继续</AppButton>
          </div>
        </template>
        <p v-else class="text-[12px] text-ink-secondary">
          {{ progress.total && progress.done === progress.total ? '已完成全部节点' : '缺少连通路径，可右键手动标记' }}
        </p>
      </section>
      <div class="space-y-1.5">
        <button
          v-for="b in paragon.boards"
          :key="b.boardKey"
          type="button"
          :class="
            cn(
              'flex w-full flex-col gap-1 rounded-sm border p-2.5 text-left transition-colors duration-120 cursor-pointer',
              activeBoard?.boardKey === b.boardKey
                ? 'border-edge-gold-bright bg-brand-gold-soft'
                : 'border-edge-subtle bg-surface-2 hover:border-edge-gold hover:bg-surface-3',
            )
          "
          @click="selectAndFocusBoard(b.boardKey)"
        >
          <div class="flex items-center justify-between gap-1.5">
            <span class="text-[11px] leading-[15px] font-semibold text-ink-bronze tabular-nums">
              第 {{ b.index + 1 }} 盘
            </span>
            <AppBadge
              v-if="b.rotate % 4 !== 0"
              tone="warning"
              size="sm"
            >
              <RotateCw class="h-3 w-3" />
              <span>旋转 {{ b.rotate % 4 }} 次</span>
            </AppBadge>
            <AppBadge v-else tone="neutral" size="sm">不旋转</AppBadge>
          </div>

          <p
            :class="
              cn(
                'truncate text-[13px] leading-[20px] font-semibold',
                activeBoard?.boardKey === b.boardKey ? 'text-ink-gold' : 'text-ink-primary',
              )
            "
          >
            {{ b.boardName }}
          </p>

          <div class="flex items-center justify-between text-[11px] leading-[15px] text-ink-muted tabular-nums">
            <span class="truncate">
              {{ b.glyph?.name ?? '无雕文' }}<template v-if="b.glyph && b.glyph.rank > 0"> Lv.{{ b.glyph.rank }}</template>
            </span>
            <span class="shrink-0">
              <span v-if="boardCheckedCount(b.boardKey) > 0" class="text-status-success">
                {{ boardCheckedCount(b.boardKey) }}/
              </span>
              {{ b.activeCount }}
            </span>
          </div>
        </button>
      </div>
    </AppCard>

    <!-- 中央：HTML5 Canvas 2D 多盘拼接 / 单盘聚焦 -->
    <div class="min-h-[340px] h-[calc(100dvh-220px)] xl:h-[calc(100dvh-180px)]">
      <D4ParagonCanvas
        ref="canvasRef"
        :boards="paragon.boards"
        :available="available"
        :suggested-id="progress.next?.id"
        :selected-board-key="activeBoard?.boardKey ?? ''"
        :checked-nodes="checkedNodes"
        :mode="canvasMode"
        @update:selected-board-key="emit('update:selectedBoardKey', $event)"
        @update:mode="canvasMode = $event"
        @toggle-check="emit('toggleCheck', $event)"
      />
    </div>

    <!-- 右栏：当前雕文详情 + 必点传奇/稀有节点导航 -->
    <AppCard
      v-if="activeBoard"
      variant="panel"
      padding="sm"
      class="flex max-h-[calc(100dvh-220px)] xl:max-h-[calc(100dvh-180px)] flex-col gap-3 overflow-y-auto col-span-2 xl:col-span-1"
    >
      <section class="space-y-2 rounded-sm border border-edge-subtle bg-surface-2 p-2.5">
        <div class="flex items-center justify-between gap-2">
          <div class="flex min-w-0 items-center gap-2">
            <img
              v-if="activeBoard.glyph?.iconUrl"
              :src="activeBoard.glyph.iconUrl"
              :alt="activeBoard.glyph.name"
              class="h-9 w-9 shrink-0 rounded-sm border border-edge-gold bg-surface-0 object-contain p-0.5"
            />
            <h3 class="truncate text-[14px] leading-[20px] font-semibold text-ink-gold">
              {{ activeBoard.glyph?.name ?? '当前盘雕文' }}
            </h3>
          </div>
          <AppBadge v-if="activeBoard.glyph && activeBoard.glyph.rank > 0" tone="gold" size="sm" class="shrink-0">
            Lv.{{ activeBoard.glyph.rank }}
          </AppBadge>
        </div>

        <template v-if="activeBoard.glyph">
          <p v-if="activeBoard.glyph.effectDesc" class="text-[12px] leading-[18px] text-ink-primary">
            {{ activeBoard.glyph.effectDesc }}
          </p>
          <p v-if="activeBoard.glyph.bonusDesc" class="text-[12px] leading-[18px] text-status-info">
            额外：{{ activeBoard.glyph.bonusDesc }}
          </p>
          <p v-if="activeBoard.glyph.legendaryBonusDesc" class="text-[12px] leading-[18px] text-rarity-legendary">
            传奇：{{ activeBoard.glyph.legendaryBonusDesc }}
          </p>

          <div class="grid grid-cols-4 gap-1 border-t border-edge-subtle pt-2 text-center text-[11px] leading-[15px] tabular-nums">
            <div class="rounded-sm bg-surface-1 py-1">
              <p class="text-ink-muted">力量</p>
              <p class="font-semibold text-ink-primary">+{{ radiusStats.str }}</p>
            </div>
            <div class="rounded-sm bg-surface-1 py-1">
              <p class="text-ink-muted">智力</p>
              <p class="font-semibold text-ink-gold">+{{ radiusStats.int }}</p>
            </div>
            <div class="rounded-sm bg-surface-1 py-1">
              <p class="text-ink-muted">敏捷</p>
              <p class="font-semibold text-ink-primary">+{{ radiusStats.dex }}</p>
            </div>
            <div class="rounded-sm bg-surface-1 py-1">
              <p class="text-ink-muted">意力</p>
              <p class="font-semibold text-ink-primary">+{{ radiusStats.will }}</p>
            </div>
          </div>
        </template>
        <p v-else class="text-[12px] leading-[18px] text-ink-muted">
          本盘暂未镶嵌特定雕文，可查看核心节点路径。
        </p>
      </section>

      <section class="space-y-2">
        <div class="flex items-center justify-between">
          <h3 class="text-[13px] leading-[20px] font-semibold text-ink-primary">必点关键节点</h3>
          <span class="text-[11px] leading-[15px] text-ink-muted tabular-nums">
            {{ activeBoard.keyNodes.length }} 个
          </span>
        </div>

        <div class="space-y-1.5">
          <button
            v-for="(node, idx) in activeBoard.keyNodes"
            :key="`${node.row}-${node.col}-${idx}`"
            type="button"
            class="flex w-full items-start justify-between gap-2 rounded-sm border border-edge-subtle bg-surface-2 px-2.5 py-2 text-left transition-colors duration-120 hover:border-edge-gold hover:bg-surface-3 cursor-pointer"
            @click="focusKeyNode(node)"
          >
            <div class="min-w-0">
              <p
                :class="
                  cn(
                    'truncate text-[12px] leading-[18px] font-semibold',
                    node.rarity >= 4
                      ? 'text-rarity-legendary'
                      : node.rarity === 3
                        ? 'text-rarity-rare'
                        : node.isSocket
                          ? 'text-d4-greater'
                          : 'text-status-success',
                  )
                "
              >
                {{ node.name }}
              </p>
              <p class="line-clamp-2 text-[11px] leading-[15px] text-ink-muted">
                {{ node.description }}
              </p>
            </div>

            <div class="flex shrink-0 items-center gap-1 text-ink-muted">
              <Check
                v-if="checkedNodes[`${activeBoard.boardKey}:${node.row}:${node.col}`]"
                class="h-3.5 w-3.5 text-status-success"
              />
              <Crosshair class="h-3.5 w-3.5" />
            </div>
          </button>
        </div>
      </section>
    </AppCard>
  </div>
</template>
