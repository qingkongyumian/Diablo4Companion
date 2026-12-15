<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue';
import {
  Cpu,
  Download,
  Globe,
  Keyboard,
  Layers,
  ShieldCheck,
} from 'lucide-vue-next';
import {
  AppBadge,
  AppButton,
  AppCard,
  AppSelect,
  AppSkeleton,
  type SelectOption,
} from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { useSettingsStore, type SettingsSection } from '@/stores/settings';
import type { HotkeyBindingDto } from '@/api/types';

const store = useSettingsStore();
const toast = useToast();

const recordingHotkeyId = ref<string | null>(null);

const sectionItems: { key: SettingsSection; label: string; icon: unknown }[] = [
  { key: 'general', label: '常规与语言', icon: Globe },
  { key: 'ocr', label: 'OCR 与识别引擎', icon: Cpu },
  { key: 'overlay', label: '浮层与过滤开关', icon: Layers },
  { key: 'hotkeys', label: '全局快捷键录制', icon: Keyboard },
  { key: 'presets', label: '屏幕分辨率预设', icon: ShieldCheck },
];

const markerModeOptions: SelectOption[] = [
  { value: 'Show All', label: '显示全部命中（标准模式）' },
  { value: 'Hide Unwanted', label: '隐藏非目标词缀' },
  { value: 'Minimal', label: '极简角标提示' },
];

const sigilModeOptions: SelectOption[] = [
  { value: 'Whitelisting', label: '白名单保留模式（高亮优质地下城）' },
  { value: 'Blacklisting', label: '黑名单警报模式（标红避雷词条）' },
];

function mapChoices(list?: { value: string; label: string }[]): SelectOption[] {
  return (list ?? []).map((x) => ({ value: x.value, label: x.label }));
}

async function patchSetting(patch: Record<string, unknown>, message = '设置已即时保存') {
  try {
    await store.updatePatch(patch);
    toast.success(message);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function startHotkeyRecord(hotkey: HotkeyBindingDto) {
  if (recordingHotkeyId.value === hotkey.id) {
    await cancelHotkeyRecord();
    return;
  }
  recordingHotkeyId.value = hotkey.id;
  await store.setHotkeyRecording(true);
}

async function cancelHotkeyRecord() {
  if (!recordingHotkeyId.value) return;
  recordingHotkeyId.value = null;
  await store.setHotkeyRecording(false);
}

async function handleHotkeyCapture(e: KeyboardEvent) {
  if (!recordingHotkeyId.value) return;
  e.preventDefault();
  e.stopPropagation();

  if (e.key === 'Escape') {
    await cancelHotkeyRecord();
    return;
  }

  const ignoredKeys = new Set(['Control', 'Shift', 'Alt', 'Meta', 'OS', 'Dead']);
  if (ignoredKeys.has(e.key)) return;

  const mods: string[] = [];
  if (e.ctrlKey) mods.push('Control');
  if (e.altKey) mods.push('Alt');
  if (e.shiftKey) mods.push('Shift');

  let normalizedKey = e.key.toUpperCase();
  if (e.code.startsWith('Key') && e.code.length === 4) {
    normalizedKey = e.code.slice(3);
  } else if (e.code.startsWith('F') && /^F\d{1,2}$/.test(e.code)) {
    normalizedKey = e.code;
  } else if (e.code.startsWith('Digit') && e.code.length === 6) {
    normalizedKey = `D${e.code.slice(5)}`;
  }

  const targetId = recordingHotkeyId.value;
  recordingHotkeyId.value = null;
  try {
    await store.updateHotkey({
      id: targetId,
      isEnabled: true,
      modifiers: mods.join(', '),
      key: normalizedKey,
    });
    toast.success('已保存并重注册全局快捷键');
  } catch (err) {
    await store.setHotkeyRecording(false);
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function toggleHotkeyEnabled(hk: HotkeyBindingDto) {
  await store.updateHotkey({
    id: hk.id,
    isEnabled: !hk.isEnabled,
  });
  toast.success(`${hk.label}${!hk.isEnabled ? '已启用' : '已停用'}`);
}

onMounted(() => {
  void store.load();
  window.addEventListener('keydown', handleHotkeyCapture, true);
});

onBeforeUnmount(() => {
  window.removeEventListener('keydown', handleHotkeyCapture, true);
  if (recordingHotkeyId.value) {
    void store.setHotkeyRecording(false);
  }
});
</script>

<template>
  <div class="flex h-full flex-col overflow-hidden lg:flex-row">
    <!-- Template B 左侧导航 -->
    <aside class="shrink-0 border-b border-edge-subtle bg-surface-1 p-3 lg:w-[240px] lg:border-r lg:border-b-0">
      <div class="mb-3">
        <h1 class="font-display text-[16px] leading-[22px] font-bold text-ink-primary">
          系统设置
        </h1>
        <p class="mt-0.5 text-[11px] leading-[15px] text-ink-muted">
          所有改动即时落盘到 Config/Settings.json
        </p>
      </div>

      <nav class="flex gap-1.5 overflow-x-auto lg:flex-col lg:overflow-visible">
        <button
          v-for="item in sectionItems"
          :key="item.key"
          type="button"
          :class="[
            'flex shrink-0 items-center gap-2.5 rounded-md border px-2.5 py-2 text-[13px] leading-[20px] font-medium transition-colors duration-120 cursor-pointer',
            store.section === item.key
              ? 'border-edge-gold bg-brand-gold-soft text-ink-gold'
              : 'border-transparent bg-surface-2/60 text-ink-secondary hover:bg-surface-3 hover:text-ink-primary',
          ]"
          @click="store.section = item.key"
        >
          <component :is="item.icon" class="h-4 w-4 shrink-0" />
          <span>{{ item.label }}</span>
        </button>
      </nav>
    </aside>

    <!-- 右侧配置区 -->
    <section class="min-h-0 min-w-0 flex-1 overflow-y-auto p-3 sm:p-4">
      <div v-if="store.loading && !store.data" class="space-y-3">
        <AppSkeleton class="h-[140px]" />
        <AppSkeleton class="h-[180px]" />
      </div>

      <template v-else-if="store.data">
        <!-- 1. 常规与语言 -->
        <div v-if="store.section === 'general'" class="max-w-[780px] space-y-3">
          <AppCard variant="panel" padding="md" class="space-y-4">
            <h2 class="text-[14px] leading-[20px] font-semibold text-ink-gold">
              界面与游戏词缀语言
            </h2>
            <div class="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div>
                <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">桌面界面语言</label>
                <AppSelect
                  :model-value="store.data.general.selectedAppLanguage"
                  :options="mapChoices(store.data.availableAppLanguages)"
                  @update:model-value="patchSetting({ selectedAppLanguage: $event })"
                />
              </div>
              <div>
                <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">游戏客户端词缀库语言 (OCR 匹配)</label>
                <AppSelect
                  :model-value="store.data.general.selectedAffixLanguage"
                  :options="mapChoices(store.data.availableAffixLanguages)"
                  @update:model-value="patchSetting({ selectedAffixLanguage: $event }, '已切换游戏词缀语言库')"
                />
              </div>
            </div>
          </AppCard>

          <AppCard variant="panel" padding="md" class="space-y-2.5">
            <h2 class="text-[14px] leading-[20px] font-semibold text-ink-gold">
              窗口行为与事件提醒
            </h2>
            <label
              v-for="item in [
                { key: 'isTopMost', label: '主窗口置顶显示 (Topmost)', val: store.data.general.isTopMost },
                { key: 'minimizeToTray', label: '最小化时收起到系统托盘', val: store.data.general.minimizeToTray },
                { key: 'launchMinimized', label: '启动后自动最小化到托盘', val: store.data.general.launchMinimized },
                { key: 'controllerMode', label: '手柄操控适配模式（Tooltip 宽框优化）', val: store.data.general.controllerMode },
                { key: 'isWorldEventRemindersEnabled', label: '世界 Boss / 军团 / 狂潮开场前托盘提醒', val: store.data.general.isWorldEventRemindersEnabled },
                { key: 'checkForUpdates', label: '启动时检查版本与赛季数据更新', val: store.data.general.checkForUpdates },
              ]"
              :key="item.key"
              class="flex items-center justify-between gap-3 border-b border-edge-subtle/60 pb-2 text-[13px] leading-[20px] text-ink-primary cursor-pointer"
            >
              <span>{{ item.label }}</span>
              <input
                type="checkbox"
                :checked="item.val"
                class="h-4 w-4 accent-edge-gold cursor-pointer"
                @change="patchSetting({ [item.key]: ($event.target as HTMLInputElement).checked })"
              />
            </label>
          </AppCard>
        </div>

        <!-- 2. OCR 与识别引擎 -->
        <div v-else-if="store.section === 'ocr'" class="max-w-[780px] space-y-3">
          <AppCard variant="panel" padding="md" class="space-y-4">
            <h2 class="text-[14px] leading-[20px] font-semibold text-ink-gold">
              OCR 引擎与截屏节流
            </h2>

            <div class="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div>
                <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">文字识别引擎</label>
                <AppSelect
                  :model-value="store.data.ocr.ocrEngineType"
                  :options="mapChoices(store.data.availableOcrEngines)"
                  @update:model-value="patchSetting({ ocrEngineType: $event }, '已切换 OCR 识别引擎')"
                />
              </div>

              <div>
                <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">低置信度告警阈值 (%)</label>
                <input
                  type="number"
                  min="40"
                  max="99"
                  :value="store.data.ocr.ocrLowConfidenceThreshold"
                  class="h-[34px] w-full rounded-md border border-edge-strong bg-surface-2 px-3 text-[13px] leading-[20px] text-ink-primary tabular-nums focus:border-edge-gold focus:outline-none"
                  @change="patchSetting({ ocrLowConfidenceThreshold: Number(($event.target as HTMLInputElement).value) })"
                />
              </div>

              <div>
                <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">截屏检测间隔 (ms)</label>
                <input
                  type="number"
                  min="10"
                  max="2000"
                  :value="store.data.ocr.screenCaptureDelay"
                  class="h-[34px] w-full rounded-md border border-edge-strong bg-surface-2 px-3 text-[13px] leading-[20px] text-ink-primary tabular-nums focus:border-edge-gold focus:outline-none"
                  @change="patchSetting({ screenCaptureDelay: Number(($event.target as HTMLInputElement).value) })"
                />
              </div>

              <div>
                <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">二值化亮度下限 (ThresholdMin)</label>
                <input
                  type="number"
                  min="0"
                  max="255"
                  :value="store.data.ocr.thresholdMin"
                  class="h-[34px] w-full rounded-md border border-edge-strong bg-surface-2 px-3 text-[13px] leading-[20px] text-ink-primary tabular-nums focus:border-edge-gold focus:outline-none"
                  @change="patchSetting({ thresholdMin: Number(($event.target as HTMLInputElement).value) })"
                />
              </div>
            </div>

            <div class="space-y-2 border-t border-edge-subtle pt-3">
              <label
                v-for="item in [
                  { key: 'isAdaptiveCaptureEnabled', label: '智能自适应节能截屏（非战斗/无变化自动降频）', val: store.data.ocr.isAdaptiveCaptureEnabled },
                  { key: 'isFrameDeduplicationEnabled', label: '启用画面帧去重缓存（静止鼠标零重复 OCR）', val: store.data.ocr.isFrameDeduplicationEnabled },
                  { key: 'isDebugInfoEnabled', label: '浮层显示调试边框与 OCR 耗时标签', val: store.data.ocr.isDebugInfoEnabled },
                ]"
                :key="item.key"
                class="flex items-center justify-between gap-3 text-[13px] leading-[20px] text-ink-primary cursor-pointer"
              >
                <span>{{ item.label }}</span>
                <input
                  type="checkbox"
                  :checked="item.val"
                  class="h-4 w-4 accent-edge-gold cursor-pointer"
                  @change="patchSetting({ [item.key]: ($event.target as HTMLInputElement).checked })"
                />
              </label>
            </div>
          </AppCard>
        </div>

        <!-- 3. 浮层与过滤开关 -->
        <div v-else-if="store.section === 'overlay'" class="max-w-[780px] space-y-3">
          <AppCard variant="panel" padding="md" class="space-y-4">
            <h2 class="text-[14px] leading-[20px] font-semibold text-ink-gold">
              游戏内标框与筛选策略
            </h2>
            <div class="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div>
                <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">浮层标记展示模式</label>
                <AppSelect
                  :model-value="store.data.overlay.selectedOverlayMarkerMode"
                  :options="markerModeOptions"
                  @update:model-value="patchSetting({ selectedOverlayMarkerMode: $event })"
                />
              </div>
              <div>
                <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">噩梦地下城徽记模式</label>
                <AppSelect
                  :model-value="store.data.overlay.selectedSigilDisplayMode"
                  :options="sigilModeOptions"
                  @update:model-value="patchSetting({ selectedSigilDisplayMode: $event })"
                />
              </div>
            </div>

            <div class="grid grid-cols-1 gap-2 sm:grid-cols-2">
              <label
                v-for="item in [
                  { key: 'isAspectDetectionEnabled', label: '识别传奇威能', val: store.data.overlay.isAspectDetectionEnabled },
                  { key: 'isUniqueDetectionEnabled', label: '识别暗金 / 神话装', val: store.data.overlay.isUniqueDetectionEnabled },
                  { key: 'isRuneDetectionEnabled', label: '识别符文之语', val: store.data.overlay.isRuneDetectionEnabled },
                  { key: 'isTemperedAffixDetectionEnabled', label: '识别回火词缀', val: store.data.overlay.isTemperedAffixDetectionEnabled },
                  { key: 'isTradeOverlayEnabled', label: '启用高价值交易提醒', val: store.data.overlay.isTradeOverlayEnabled },
                  { key: 'isJunkScreeningEnabled', label: '低匹配分解建议角标', val: store.data.overlay.isJunkScreeningEnabled },
                  { key: 'isCrossClassRadarEnabled', label: '跨职业高价值极品雷达', val: store.data.overlay.isCrossClassRadarEnabled },
                  { key: 'isEnchantLiveHintEnabled', label: '附魔界面悬停直觉提示', val: store.data.overlay.isEnchantLiveHintEnabled },
                  { key: 'isMultiBuildModeEnabled', label: '多 BD 并行对比标框', val: store.data.overlay.isMultiBuildModeEnabled },
                  { key: 'isPerformanceMonitorEnabled', label: '开启刷图 CPU/内存背景采样', val: store.data.overlay.isPerformanceMonitorEnabled },
                ]"
                :key="item.key"
                class="flex items-center justify-between gap-2 rounded-sm border border-edge-subtle bg-surface-2 px-2.5 py-2 text-[12px] leading-[18px] text-ink-primary cursor-pointer"
              >
                <span>{{ item.label }}</span>
                <input
                  type="checkbox"
                  :checked="item.val"
                  class="h-4 w-4 accent-edge-gold cursor-pointer"
                  @change="patchSetting({ [item.key]: ($event.target as HTMLInputElement).checked })"
                />
              </label>
            </div>
          </AppCard>
        </div>

        <!-- 4. 全局快捷键录制 -->
        <div v-else-if="store.section === 'hotkeys'" class="max-w-[780px] space-y-2.5">
          <AppCard variant="panel" padding="sm" class="flex items-center justify-between gap-2">
            <p class="text-[12px] leading-[18px] text-ink-secondary">
              点击「录制」后直接按下新组合键；录制期间会自动暂停后台热键钩子，按 Esc 取消。
            </p>
            <AppBadge v-if="recordingHotkeyId" tone="warning" size="sm">
              等待按键中...
            </AppBadge>
          </AppCard>

          <div class="space-y-2">
            <AppCard
              v-for="hk in store.data.hotkeys"
              :key="hk.id"
              variant="elevated"
              padding="sm"
              class="flex flex-wrap items-center justify-between gap-2"
            >
              <div class="flex items-center gap-2.5">
                <input
                  type="checkbox"
                  :checked="hk.isEnabled"
                  class="h-4 w-4 accent-edge-gold cursor-pointer"
                  @change="toggleHotkeyEnabled(hk)"
                />
                <span class="text-[13px] leading-[20px] font-medium text-ink-primary">
                  {{ hk.label }}
                </span>
              </div>

              <div class="flex items-center gap-2">
                <kbd class="rounded-sm border border-edge-strong bg-surface-2 px-2.5 py-1 font-mono text-[12px] leading-[18px] text-ink-gold tabular-nums">
                  {{ recordingHotkeyId === hk.id ? '请按下新按键...' : hk.display }}
                </kbd>
                <AppButton
                  :variant="recordingHotkeyId === hk.id ? 'danger' : 'secondary'"
                  size="sm"
                  @click="startHotkeyRecord(hk)"
                >
                  {{ recordingHotkeyId === hk.id ? '取消' : '录制' }}
                </AppButton>
              </div>
            </AppCard>
          </div>
        </div>

        <!-- 5. 屏幕分辨率系统预设 -->
        <div v-else class="max-w-[780px] space-y-2.5">
          <AppCard variant="panel" padding="sm" class="flex flex-wrap items-center justify-between gap-2">
            <span class="text-[13px] leading-[20px] text-ink-secondary">
              当前使用识别预设：<strong class="text-ink-gold">{{ store.data.ocr.selectedSystemPreset }}</strong>
            </span>
          </AppCard>

          <div class="grid grid-cols-1 gap-2 sm:grid-cols-2">
            <AppCard
              v-for="preset in store.data.systemPresets"
              :key="preset.fileName"
              variant="elevated"
              padding="md"
              :class="[
                'flex items-center justify-between gap-2',
                store.data.ocr.selectedSystemPreset === preset.fileName && 'border-edge-gold bg-brand-gold-soft/20',
              ]"
            >
              <div class="min-w-0">
                <p class="truncate text-[13px] leading-[20px] font-semibold text-ink-primary">
                  {{ preset.fileName }}
                </p>
                <p class="text-[11px] leading-[15px] text-ink-muted tabular-nums">
                  {{ preset.resolution }} · {{ preset.config }} · Tooltip 宽 {{ preset.tooltipWidth || '—' }}
                </p>
              </div>
              <div class="flex shrink-0 items-center gap-1.5">
                <AppButton
                  variant="secondary"
                  size="sm"
                  @click="patchSetting({ selectedSystemPreset: preset.fileName }, `已切换预设 ${preset.fileName}`)"
                >
                  启用
                </AppButton>
                <AppButton
                  variant="icon"
                  size="sm"
                  tooltip="下载 / 更新此分辨率模板包"
                  @click="store.downloadSystemPreset(preset.fileName)"
                >
                  <Download class="h-3.5 w-3.5" />
                </AppButton>
              </div>
            </AppCard>
          </div>
        </div>
      </template>
    </section>
  </div>
</template>
