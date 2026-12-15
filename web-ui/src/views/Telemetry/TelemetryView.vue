<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue';
import {
  Activity,
  Camera,
  Flag,
  FolderOpen,
  Pause,
  Play,
  RefreshCw,
  RotateCcw,
  Square,
} from 'lucide-vue-next';
import {
  AppBadge,
  AppButton,
  AppCard,
  AppEmptyState,
  AppInput,
  AppSearchInput,
  AppSkeleton,
} from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { useTelemetryStore } from '@/stores/telemetry';

const store = useTelemetryStore();
const toast = useToast();

const feedbackNote = ref('');
const searchRef = ref<InstanceType<typeof AppSearchInput> | null>(null);

function buildPolylinePoints(values: number[], width: number, height: number, minFloor = 0): string {
  if (values.length === 0) return '';
  if (values.length === 1) {
    return `0,${height / 2} ${width},${height / 2}`;
  }
  const minVal = Math.min(minFloor, ...values);
  const maxVal = Math.max(minVal + 1, ...values);
  return values
    .map((val, idx) => {
      const x = (idx / (values.length - 1)) * width;
      const ratio = (val - minVal) / (maxVal - minVal);
      const y = height - 6 - ratio * (height - 14);
      return `${x.toFixed(1)},${y.toFixed(1)}`;
    })
    .join(' ');
}

const ocrChartPoints = computed(() =>
  buildPolylinePoints(store.snapshot?.performance.recentOcrLatencies ?? [], 360, 108, 0),
);

const cpuChartPoints = computed(() =>
  buildPolylinePoints(store.snapshot?.performance.recentCpuSamples ?? [], 360, 108, 0),
);

const filteredSamples = computed(() => {
  const list = store.snapshot?.recentFeedbackSamples ?? [];
  const q = store.sampleQuery.trim().toLowerCase();
  if (!q) return list;
  return list.filter(
    (s) =>
      s.folderName.toLowerCase().includes(q) ||
      s.note.toLowerCase().includes(q) ||
      s.itemType.toLowerCase().includes(q) ||
      s.ocrEngine.toLowerCase().includes(q),
  );
});

async function handleRecordFeedback() {
  const msg = await store.recordFeedback(feedbackNote.value.trim() || undefined);
  feedbackNote.value = '';
  toast.info(msg);
}

function handleKeyDown(e: KeyboardEvent) {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'f') {
    e.preventDefault();
    searchRef.value?.focus();
  }
}

onMounted(() => {
  void store.load();
  store.startListeners();
  window.addEventListener('keydown', handleKeyDown);
});

onBeforeUnmount(() => {
  store.stopListeners();
  window.removeEventListener('keydown', handleKeyDown);
});
</script>

<template>
  <div class="flex h-full flex-col overflow-hidden md:flex-row">
    <!-- Template C 左侧：刷图秒表、实时遥测控制与误识采样入口 -->
    <aside class="shrink-0 overflow-y-auto border-b border-edge-subtle bg-surface-1 p-3 md:w-[252px] md:border-r md:border-b-0">
      <div class="space-y-3">
        <div>
          <h1 class="font-display text-[16px] leading-[22px] font-bold text-ink-primary">
            刷图监控与复盘
          </h1>
          <p class="mt-0.5 text-[11px] leading-[15px] text-ink-muted">
            零内存读取 · 计圈效率 · OCR 误识导出
          </p>
        </div>

        <div
          v-if="store.snapshot"
          class="rounded-md border border-edge-gold bg-brand-gold-soft/20 p-3 space-y-2.5"
        >
          <div class="flex items-center justify-between">
            <span class="text-[11px] leading-[15px] font-semibold text-ink-secondary">本次刷图秒表</span>
            <AppBadge :tone="store.snapshot.farming.isRunning ? 'success' : 'neutral'" size="sm">
              {{ store.snapshot.farming.isRunning ? '计时中' : '已暂停' }}
            </AppBadge>
          </div>
          <p class="font-mono text-[22px] leading-[28px] font-bold text-ink-gold tabular-nums">
            {{ store.snapshot.farming.elapsedText }}
          </p>
          <div class="grid grid-cols-2 gap-1.5 text-[11px] leading-[15px] text-ink-secondary tabular-nums">
            <span>已完成：{{ store.snapshot.farming.lapCount }} 圈</span>
            <span>留用/小时：{{ store.snapshot.farming.keepersPerHour.toFixed(1) }}</span>
            <span>查看：{{ store.snapshot.farming.inspectedItems }} 件</span>
            <span>暗金：{{ store.snapshot.farming.uniqueItems }} 件</span>
          </div>

          <div class="grid grid-cols-2 gap-1.5 pt-1">
            <AppButton
              :variant="store.snapshot.farming.isRunning ? 'secondary' : 'primary'"
              size="sm"
              @click="store.farmingControl(store.snapshot.farming.isRunning ? 'pause' : 'start')"
            >
              <Pause v-if="store.snapshot.farming.isRunning" class="h-3.5 w-3.5" />
              <Play v-else class="h-3.5 w-3.5" />
              {{ store.snapshot.farming.isRunning ? '暂停' : '开始' }}
            </AppButton>
            <AppButton variant="secondary" size="sm" @click="store.farmingControl('lap')">
              <Flag class="h-3.5 w-3.5 text-ink-gold" />
              记一圈
            </AppButton>
            <AppButton variant="ghost" size="sm" class="col-span-2" @click="store.farmingControl('finish')">
              <Square class="h-3.5 w-3.5" />
              结束本场并归档历史
            </AppButton>
          </div>
        </div>

        <div v-if="store.snapshot" class="space-y-2 border-t border-edge-subtle pt-3">
          <div class="flex items-center justify-between text-[11px] leading-[15px]">
            <span class="font-semibold text-ink-muted">性能监控 ({{ store.snapshot.ocrEngine }})</span>
            <AppBadge :tone="store.snapshot.performance.isRecording ? 'info' : 'neutral'" size="sm">
              {{ store.snapshot.performance.isRecording ? '采样中' : '未采样' }}
            </AppBadge>
          </div>
          <div class="flex gap-1.5">
            <AppButton
              variant="secondary"
              size="sm"
              class="flex-1"
              @click="store.perfControl(store.snapshot.performance.isRecording ? 'stop' : 'start')"
            >
              {{ store.snapshot.performance.isRecording ? '停止采样' : '开始采样' }}
            </AppButton>
            <AppButton variant="icon" size="sm" tooltip="立即采样一次 CPU/RAM" @click="store.perfControl('sample')">
              <RefreshCw class="h-3.5 w-3.5" />
            </AppButton>
            <AppButton variant="icon" size="sm" tooltip="清空性能采样历史" @click="store.perfControl('reset')">
              <RotateCcw class="h-3.5 w-3.5" />
            </AppButton>
          </div>
        </div>

        <div class="space-y-2 border-t border-edge-subtle pt-3">
          <label class="block text-[11px] leading-[15px] font-semibold text-ink-muted">
            一键采集 OCR 误识样本 (Ctrl+Shift+F8)
          </label>
          <AppInput v-model="feedbackNote" placeholder="可选备注：例如 未识别出冷却词缀" />
          <div class="flex gap-1.5">
            <AppButton variant="secondary" size="sm" class="flex-1" @click="handleRecordFeedback">
              <Camera class="h-3.5 w-3.5 text-ink-gold" />
              立即采集
            </AppButton>
            <AppButton variant="icon" size="sm" tooltip="打开误识反馈目录" @click="store.openFeedbackFolder()">
              <FolderOpen class="h-3.5 w-3.5" />
            </AppButton>
          </div>
        </div>
      </div>
    </aside>

    <!-- Template C 右侧：延迟折线图 + 历史场次 + 样本列表 -->
    <section class="min-h-0 min-w-0 flex-1 overflow-y-auto p-3 sm:p-4 space-y-4">
      <div v-if="store.loading && !store.snapshot" class="space-y-3">
        <AppSkeleton class="h-[160px]" />
        <AppSkeleton class="h-[220px]" />
      </div>

      <template v-else-if="store.snapshot">
        <!-- 双折线图卡片 -->
        <div class="grid grid-cols-1 gap-3 lg:grid-cols-2">
          <AppCard variant="panel" padding="md" class="space-y-2">
            <div class="flex items-center justify-between">
              <span class="flex items-center gap-1.5 text-[13px] leading-[20px] font-semibold text-ink-primary">
                <Activity class="h-4 w-4 text-ink-gold" />
                OCR 单帧识别耗时趋势 (ms)
              </span>
              <span class="font-mono text-[12px] leading-[18px] text-ink-gold tabular-nums">
                P50 {{ store.snapshot.performance.ocrP50Ms }}ms · P95 {{ store.snapshot.performance.ocrP95Ms }}ms
              </span>
            </div>
            <div class="rounded-sm border border-edge-subtle bg-surface-0 p-2">
              <svg viewBox="0 0 360 108" class="h-[108px] w-full">
                <line x1="0" y1="54" x2="360" y2="54" stroke-width="1" class="stroke-edge-subtle" />
                <polyline
                  v-if="ocrChartPoints"
                  :points="ocrChartPoints"
                  fill="none"
                  stroke-width="2"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                  class="stroke-ink-gold"
                />
              </svg>
            </div>
          </AppCard>

          <AppCard variant="panel" padding="md" class="space-y-2">
            <div class="flex items-center justify-between">
              <span class="text-[13px] leading-[20px] font-semibold text-ink-primary">
                伴侣进程 CPU 占用 (%) · 内存 {{ store.snapshot.performance.currentRamMb.toFixed(0) }} MB
              </span>
              <span class="font-mono text-[12px] leading-[18px] text-d4-tempered tabular-nums">
                当前 {{ store.snapshot.performance.currentCpuPercent.toFixed(1) }}% · P95 {{ store.snapshot.performance.p95CpuPercent.toFixed(1) }}%
              </span>
            </div>
            <div class="rounded-sm border border-edge-subtle bg-surface-0 p-2">
              <svg viewBox="0 0 360 108" class="h-[108px] w-full">
                <line x1="0" y1="54" x2="360" y2="54" stroke-width="1" class="stroke-edge-subtle" />
                <polyline
                  v-if="cpuChartPoints"
                  :points="cpuChartPoints"
                  fill="none"
                  stroke-width="2"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                  class="stroke-d4-tempered"
                />
              </svg>
            </div>
          </AppCard>
        </div>

        <!-- 历史刷图场次 -->
        <div class="space-y-2">
          <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
            近期刷图场次记录 ({{ store.snapshot.farming.history.length }})
          </h2>
          <AppEmptyState
            v-if="store.snapshot.farming.history.length === 0"
            title="暂无已归档场次"
            description="点击左侧“开始 / 记一圈”开始计时，结束本场后会自动统计留用效率。"
          />
          <div v-else class="grid grid-cols-1 gap-2 sm:grid-cols-2">
            <AppCard
              v-for="(h, i) in store.snapshot.farming.history"
              :key="i"
              variant="elevated"
              padding="sm"
              class="flex items-center justify-between gap-2"
            >
              <div class="min-w-0">
                <p class="truncate text-[13px] leading-[20px] font-medium text-ink-primary">
                  {{ h.presetName || '未绑定方案' }}
                </p>
                <p class="text-[11px] leading-[15px] text-ink-muted tabular-nums">
                  用时 {{ Math.round(h.durationSeconds / 60) }} 分 · {{ h.lapCount }} 圈 · 留 {{ h.keeperItems }} / 看 {{ h.inspectedItems }}
                </p>
              </div>
              <AppBadge tone="gold" size="sm">
                暗金 {{ h.uniqueItems }}
              </AppBadge>
            </AppCard>
          </div>
        </div>

        <!-- OCR 误识复盘样本列表 -->
        <div class="space-y-2">
          <div class="flex flex-wrap items-center justify-between gap-2">
            <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
              OCR 误识复盘样本 ({{ store.snapshot.feedbackCount }})
            </h2>
            <AppSearchInput
              ref="searchRef"
              v-model="store.sampleQuery"
              placeholder="搜索误识部位、引擎或备注..."
              class="w-full max-w-[320px]"
            />
          </div>

          <AppEmptyState
            v-if="filteredSamples.length === 0"
            title="暂无 OCR 误识反馈样本"
            description="在游戏中遇到识别偏差时按 Ctrl+Shift+F8，即可无感保存截图与完整识别数据用于调优。"
          />

          <div v-else class="space-y-1.5">
            <AppCard
              v-for="sample in filteredSamples"
              :key="sample.folderName"
              variant="elevated"
              padding="sm"
              class="flex flex-wrap items-center justify-between gap-2"
            >
              <div class="min-w-0 flex-1">
                <div class="flex flex-wrap items-center gap-1.5">
                  <span class="font-mono text-[12px] leading-[18px] font-semibold text-ink-gold tabular-nums">
                    {{ sample.folderName }}
                  </span>
                  <AppBadge tone="info" size="sm">{{ sample.ocrEngine || 'Tesseract' }}</AppBadge>
                  <AppBadge v-if="sample.itemType" tone="neutral" size="sm">
                    {{ sample.itemType }} · IP {{ sample.itemPower }}
                  </AppBadge>
                </div>
                <p class="mt-0.5 truncate text-[12px] leading-[18px] text-ink-secondary">
                  {{ sample.note || `包含 ${sample.affixCount} 条词缀识别结果` }}
                </p>
              </div>

              <AppBadge :tone="sample.hasScreenshot ? 'success' : 'neutral'" size="sm">
                {{ sample.hasScreenshot ? '含截图 + JSON' : '仅 JSON' }}
              </AppBadge>
            </AppCard>
          </div>
        </div>
      </template>
    </section>
  </div>
</template>
