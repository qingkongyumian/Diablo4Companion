<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import { Maximize2, Swords, ZoomIn, ZoomOut } from 'lucide-vue-next';
import type { WarPlanNodeDto, WarPlanTreeDto } from '@/api/types';
import { AppBadge, AppButton } from '@/components/ui';
import { cn } from '@/lib/cn';

interface Props {
  tree: WarPlanTreeDto | null;
}

const props = defineProps<Props>();

const emit = defineEmits<{
  undo: [tree: WarPlanTreeDto];
  toggleNode: [nodeId: number];
}>();

const failedIcons = ref<Record<number, boolean>>({});
const hoveredNode = ref<WarPlanNodeDto | null>(null);
let hoverTimer: ReturnType<typeof setTimeout> | undefined;
function preview(node: WarPlanNodeDto | null) {
  clearTimeout(hoverTimer);
  hoveredNode.value = null;
  if (node) hoverTimer = setTimeout(() => { hoveredNode.value = node; }, 120);
}
onBeforeUnmount(() => clearTimeout(hoverTimer));
const zoom = ref(1);
const panX = ref(0);
const panY = ref(0);
const svgRef = ref<SVGSVGElement | null>(null);
const isPanning = ref(false);
let dragStartX = 0;
let dragStartY = 0;
let panStartX = 0;
let panStartY = 0;
let didDragMove = false;

watch(
  () => props.tree?.key,
  () => {
    preview(null);
    failedIcons.value = {};
    zoom.value = 1;
    panX.value = 0;
    panY.value = 0;
  },
);

const rawExtent = computed(() => {
  const nodes = props.tree?.nodes ?? [];
  if (nodes.length === 0) {
    return { minX: -200, maxX: 200, minY: -200, maxY: 200, minPairDist: 160 };
  }
  let minX = Infinity;
  let maxX = -Infinity;
  let minY = Infinity;
  let maxY = -Infinity;
  for (const n of nodes) {
    minX = Math.min(minX, n.x);
    maxX = Math.max(maxX, n.x);
    minY = Math.min(minY, n.y);
    maxY = Math.max(maxY, n.y);
  }
  let minPairDist = Infinity;
  for (let i = 0; i < nodes.length; i++) {
    for (let j = i + 1; j < nodes.length; j++) {
      const d = Math.hypot(nodes[i].x - nodes[j].x, nodes[i].y - nodes[j].y);
      if (d > 1 && d < minPairDist) {
        minPairDist = d;
      }
    }
  }
  if (!Number.isFinite(minPairDist)) {
    minPairDist = 160;
  }
  return { minX, maxX, minY, maxY, minPairDist };
});

const unit = computed(() => {
  const ext = rawExtent.value;
  const spanW = Math.max(240, ext.maxX - ext.minX);
  const spanH = Math.max(240, ext.maxY - ext.minY);
  const spanTarget = Math.max(1, Math.max(spanW, spanH) / 520);
  const noOverlapCap = Math.max(0.75, ext.minPairDist / 68);
  return Math.min(spanTarget, noOverlapCap);
});

const bounds = computed(() => {
  const nodes = props.tree?.nodes ?? [];
  if (nodes.length === 0) {
    return { minX: -200, minY: -200, width: 400, height: 400 };
  }
  const ext = rawExtent.value;
  const pad = 88 * unit.value;
  return {
    minX: ext.minX - pad,
    minY: ext.minY - pad,
    width: Math.max(280, ext.maxX - ext.minX + pad * 2),
    height: Math.max(280, ext.maxY - ext.minY + pad * 2),
  };
});

const viewBoxString = computed(() => {
  const b = bounds.value;
  const cx = b.minX + b.width / 2 + panX.value;
  const cy = b.minY + b.height / 2 + panY.value;
  const w = b.width / zoom.value;
  const h = b.height / zoom.value;
  return `${cx - w / 2} ${cy - h / 2} ${w} ${h}`;
});

function jointPoints(radius: number): string {
  return `0,${-radius} ${radius},0 0,${radius} ${-radius},0`;
}

function resetView() {
  zoom.value = 1;
  panX.value = 0;
  panY.value = 0;
}

function handleWheel(e: WheelEvent) {
  e.preventDefault();
  const factor = e.deltaY < 0 ? 1.16 : 0.86;
  const next = Math.min(4.5, Math.max(0.6, zoom.value * factor));
  const rect = svgRef.value?.getBoundingClientRect();
  if (!rect?.width || !rect.height) return;
  const scale = Math.max(bounds.value.width / rect.width, bounds.value.height / rect.height);
  const delta = scale * (1 / zoom.value - 1 / next);
  panX.value += (e.clientX - rect.left - rect.width / 2) * delta;
  panY.value += (e.clientY - rect.top - rect.height / 2) * delta;
  zoom.value = next;
}

function handlePointerDown(e: PointerEvent) {
  if (e.button !== 0) return;
  isPanning.value = true;
  didDragMove = false;
  dragStartX = e.clientX;
  dragStartY = e.clientY;
  panStartX = panX.value;
  panStartY = panY.value;
}

function handlePointerMove(e: PointerEvent) {
  if (!isPanning.value || !svgRef.value) return;
  const dx = e.clientX - dragStartX;
  const dy = e.clientY - dragStartY;
  if (Math.abs(dx) > 3 || Math.abs(dy) > 3) {
    didDragMove = true;
  }
  const rect = svgRef.value.getBoundingClientRect();
  if (rect.width <= 0 || rect.height <= 0) return;
  const worldPerPx = Math.max(bounds.value.width / zoom.value / rect.width, bounds.value.height / zoom.value / rect.height);
  panX.value = panStartX - dx * worldPerPx;
  panY.value = panStartY - dy * worldPerPx;
}

function handlePointerUp() {
  isPanning.value = false;
}

function handleNodeClick(node: WarPlanNodeDto) {
  if (didDragMove || node.isRoot) return;
  emit('toggleNode', node.id);
}

const nodeByIndex = computed(() => {
  const map = new Map<number, WarPlanNodeDto>();
  for (const n of props.tree?.nodes ?? []) {
    map.set(n.index, n);
  }
  return map;
});

function userRankCount(nodeId: number): number {
  return (props.tree?.userHistory ?? []).filter((id) => id === nodeId).length;
}

function isEdgeActive(n1Idx: number, n2Idx: number): boolean {
  const a = nodeByIndex.value.get(n1Idx);
  const b = nodeByIndex.value.get(n2Idx);
  if (!a || !b) return false;
  const aOn = a.isRoot || a.allocatedRank > 0 || userRankCount(a.id) > 0;
  const bOn = b.isRoot || b.allocatedRank > 0 || userRankCount(b.id) > 0;
  return aOn && bOn;
}
</script>

<template>
  <div class="relative flex h-full w-full flex-col overflow-hidden rounded-md border border-edge-subtle bg-surface-0">
    <!-- 控制栏 -->
    <div class="flex items-center justify-between border-b border-edge-subtle bg-surface-1 px-3 py-2">
      <div class="flex items-center gap-2">
        <h3 class="text-[14px] leading-[20px] font-semibold text-ink-gold">
          {{ tree?.name ?? '战争计划拓扑' }}
        </h3>
        <AppBadge v-if="tree" tone="gold" size="sm">
          方案 {{ tree.allocatedPoints }}/{{ tree.budget }} 点
        </AppBadge>
        <AppBadge v-if="tree && tree.userHistory.length > 0" tone="success" size="sm">
          已打卡 {{ tree.userHistory.length }} 点
        </AppBadge>
      </div>

      <div class="flex items-center gap-1">
        <AppButton v-if="tree?.userHistory.length" size="sm" variant="ghost" @click="emit('undo', tree)">撤销一点</AppButton>
        <AppButton variant="icon" size="sm" tooltip="放大拓扑图" @click="zoom = Math.min(4.5, zoom * 1.25)">
          <ZoomIn class="h-3.5 w-3.5" />
        </AppButton>
        <AppButton variant="icon" size="sm" tooltip="缩小拓扑图" @click="zoom = Math.max(0.6, zoom * 0.8)">
          <ZoomOut class="h-3.5 w-3.5" />
        </AppButton>
        <AppButton variant="icon" size="sm" tooltip="重置视角" @click="resetView">
          <Maximize2 class="h-3.5 w-3.5" />
        </AppButton>
      </div>
    </div>

    <!-- 交互 SVG 画布 -->
    <div
      class="relative min-h-0 flex-1 overflow-hidden bg-surface-1/60"
      @wheel="handleWheel"
      @pointerdown="handlePointerDown"
      @pointermove="handlePointerMove"
      @pointerup="handlePointerUp"
      @pointerleave="handlePointerUp"
    >
      <svg
        v-if="tree && tree.nodes.length > 0"
        ref="svgRef"
        :viewBox="viewBoxString"
        class="h-full w-full cursor-grab active:cursor-grabbing select-none"
      >
        <!-- 连线 -->
        <line
          v-for="(edge, idx) in tree.connections"
          :key="idx"
          :x1="nodeByIndex.get(edge.node1Index)?.x ?? 0"
          :y1="nodeByIndex.get(edge.node1Index)?.y ?? 0"
          :x2="nodeByIndex.get(edge.node2Index)?.x ?? 0"
          :y2="nodeByIndex.get(edge.node2Index)?.y ?? 0"
          :class="
            isEdgeActive(edge.node1Index, edge.node2Index)
              ? 'stroke-edge-gold-bright'
              : 'stroke-edge-strong'
          "
          :stroke-width="(isEdgeActive(edge.node1Index, edge.node2Index) ? 3.5 : 2) * unit"
        />

        <!-- 节点 -->
        <g
          v-for="node in tree.nodes"
          :key="node.index"
          :transform="`translate(${node.x}, ${node.y})`"
          class="cursor-pointer outline-none focus-visible:stroke-edge-gold-bright"
          :tabindex="node.isRoot ? -1 : 0"
          :role="node.isRoot ? 'img' : 'button'"
          :aria-label="`${node.name}，推荐 ${node.allocatedRank} 级，已点 ${userRankCount(node.id)} 级`"
          @focus="preview(node)"
          @blur="preview(null)"
          @mouseenter="preview(node)"
          @mouseleave="preview(null)"
          @keydown.enter.prevent="!$event.repeat && !node.isRoot && emit('toggleNode', node.id)"
          @keydown.space.prevent="!$event.repeat && !node.isRoot && emit('toggleNode', node.id)"
          @click.stop="handleNodeClick(node)"
        >
          <circle v-if="userRankCount(node.id)" :r="26 * unit" class="fill-none stroke-status-success" :stroke-width="2 * unit" />
          <polygon
            v-if="node.isJoint"
            :points="jointPoints(22 * unit)"
            :class="
              cn(
                node.allocatedRank > 0 || userRankCount(node.id) > 0
                  ? 'fill-brand-gold-soft stroke-edge-gold-bright'
                  : 'fill-surface-2 stroke-edge-strong',
              )
            "
            :stroke-width="2.2 * unit"
          />
          <circle
            v-else
            :r="(node.isRoot ? 26 : 21) * unit"
            :class="
              cn(
                node.isRoot
                  ? 'fill-brand-crimson stroke-edge-gold-bright'
                  : node.allocatedRank > 0
                    ? 'fill-brand-gold-soft stroke-edge-gold-bright'
                    : 'fill-surface-2 stroke-edge-strong',
              )
            "
            :stroke-width="(userRankCount(node.id) > 0 ? 3.5 : 2.2) * unit"
          />

          <image
            v-if="node.iconUrl && !failedIcons[node.index]"
            :href="node.iconUrl"
            :x="-14 * unit"
            :y="-14 * unit"
            :width="28 * unit"
            :height="28 * unit"
            @error="failedIcons[node.index] = true"
          />
          <text
            v-else
            text-anchor="middle"
            dominant-baseline="central"
            :font-size="Math.round(12 * unit)"
            class="fill-ink-primary font-semibold"
          >
            {{ node.name.slice(0, 2) }}
          </text>

          <!-- 右上角点数徽标 -->
          <g v-if="!node.isRoot && node.maxRanks > 0" :transform="`translate(${16 * unit}, ${-16 * unit})`">
            <rect
              :x="-14 * unit"
              :y="-7.5 * unit"
              :width="28 * unit"
              :height="15 * unit"
              :rx="3 * unit"
              class="fill-surface-4 stroke-edge-gold"
              :stroke-width="1 * unit"
            />
            <text
              text-anchor="middle"
              dominant-baseline="central"
              :font-size="Math.round(11 * unit)"
              :class="
                node.allocatedRank > 0
                  ? 'fill-ink-gold font-semibold tabular-nums'
                  : 'fill-ink-secondary tabular-nums'
              "
            >
              {{ node.allocatedRank }}/{{ node.maxRanks }}
            </text>
          </g>

          <!-- 节点底部名称标签 -->
          <g :transform="`translate(0, ${(node.isRoot ? 31 : 26) * unit})`">
            <rect
              :x="-32 * unit"
              :y="-7.5 * unit"
              :width="64 * unit"
              :height="15 * unit"
              :rx="3 * unit"
              class="fill-surface-4/95 stroke-edge-subtle"
              :stroke-width="0.9 * unit"
            />
            <text
              text-anchor="middle"
              dominant-baseline="central"
              :font-size="Math.round(11 * unit)"
              :class="node.allocatedRank > 0 || node.isRoot ? 'fill-ink-primary font-medium' : 'fill-ink-secondary'"
            >
              {{ node.name.slice(0, 5) }}
            </text>
          </g>
        </g>
      </svg>

      <div v-else class="flex h-full flex-col items-center justify-center gap-2 text-ink-muted">
        <Swords class="h-6 w-6 opacity-60" />
        <p class="text-[12px] leading-[18px]">暂无战争计划节点数据</p>
      </div>

      <!-- 左下角操作提示 -->
      <div
        v-if="tree && tree.nodes.length > 0"
        class="pointer-events-none absolute bottom-2.5 left-3 rounded-sm border border-edge-subtle bg-surface-1/90 px-2 py-1 text-[11px] leading-[15px] text-ink-secondary tabular-nums"
      >
        {{ Math.round(zoom * 100) }}% · 金色推荐 · 绿圈已点 · {{ tree.budget > 0 && tree.userHistory.length >= tree.budget ? '点数已满，请先撤销' : '点击或回车打卡' }}
      </div>

      <!-- 底部悬停详情卡 -->
      <div
        v-if="hoveredNode"
        class="pointer-events-none absolute right-3 bottom-3 left-3 rounded-md border border-edge-gold bg-surface-4 p-3 text-ink-primary"
      >
        <div class="flex items-center justify-between gap-2">
          <span class="text-[14px] leading-[20px] font-bold text-ink-gold">
            {{ hoveredNode.name }}
          </span>
          <AppBadge tone="gold" size="sm">
            推荐 {{ hoveredNode.allocatedRank }}/{{ hoveredNode.maxRanks }} 级 · 已打卡 {{ userRankCount(hoveredNode.id) }}
          </AppBadge>
        </div>
        <div v-if="hoveredNode.descByRank.length > 0" class="mt-1.5 space-y-0.5 text-[12px] leading-[18px] text-ink-secondary">
          <p v-for="(line, li) in hoveredNode.descByRank" :key="li">
            <span class="font-semibold text-ink-bronze tabular-nums">Lv.{{ li + 1 }}：</span>{{ line }}
          </p>
        </div>
      </div>
    </div>
  </div>
</template>
