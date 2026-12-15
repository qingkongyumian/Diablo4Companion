<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import {
  Bot,
  CheckCircle2,
  ClipboardCopy,
  ExternalLink,
  FileText,
  Lock,
  LockOpen,
  Radio,
  ScanLine,
  Send,
  Skull,
  Sparkles,
  Square,
  UserPlus,
  Wrench,
} from 'lucide-vue-next';
import { advisorApi } from '@/api/endpoints';
import type {
  AdvisorAnswerDto,
  AdvisorDetailMode,
  AdvisorFocusMode,
  AdvisorTurnItem,
  BuildSectionsDto,
  SlotDiagnosticDto,
  StudioSlotDto,
} from '@/api/types';
import {
  AppBadge,
  AppButton,
  AppCard,
  AppEmptyState,
  AppInput,
  AppSelect,
  type SelectOption,
} from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { cn } from '@/lib/cn';
import { getSlotIconUrl, getStaticIconUrl, getWebsiteIconUrl } from '@/lib/staticAssets';
import { useStudioStore } from '@/stores/studio';

const studio = useStudioStore();
const toast = useToast();

const report = computed(() => studio.diagnostics?.report ?? null);
const activePresetMeta = computed(() => studio.activePresetSummary);

// 档案切换与新建
const showNewProfile = ref(false);
const newProfileName = ref('');
const profileOptions = computed<SelectOption[]>(() =>
  (studio.diagnostics?.profiles ?? ['默认角色']).map((p) => ({
    value: p,
    label: p,
  })),
);

async function handleCreateProfile() {
  const clean = newProfileName.value.trim();
  if (!clean) return;
  await studio.createProfile(clean);
  newProfileName.value = '';
  showNewProfile.value = false;
  toast.success(`已创建并切换角色档案：${clean}`);
}

// 目标部位查表（关联外站目标与游戏实穿）
const targetSlotMap = computed(() => {
  const map = new Map<string, StudioSlotDto>();
  for (const s of studio.context?.slots ?? []) {
    map.set(s.slotKey.toLowerCase(), s);
  }
  return map;
});

function getTargetSlot(slotKey: string): StudioSlotDto | undefined {
  return targetSlotMap.value.get(slotKey.toLowerCase());
}

const comparisonSlots = computed<SlotDiagnosticDto[]>(() => {
  const slots = report.value?.slots ?? [];
  if (targetSlotMap.value.size === 0) return slots;
  return slots.filter((s) => targetSlotMap.value.has(s.slotKey.toLowerCase()));
});

// 四大系统对照（游戏提取 vs 外站目标）
type SectionTabKey = 'charms' | 'skills' | 'paragon' | 'warPlans';
const activeSectionTab = ref<SectionTabKey>('charms');
const sectionTabs: { key: SectionTabKey; pageIndex: number; label: string }[] = [
  { key: 'charms', pageIndex: 0, label: '护身符与封印' },
  { key: 'skills', pageIndex: 1, label: '技能与加点' },
  { key: 'paragon', pageIndex: 2, label: '巅峰与雕文' },
  { key: 'warPlans', pageIndex: 3, label: '战争计划' },
];

const editableManual = reactive<BuildSectionsDto>({
  charms: '',
  skills: '',
  paragon: '',
  warPlans: '',
});

const draftEdits = reactive<string[]>(['', '', '', '']);

watch(
  () => studio.diagnostics?.manualSections,
  (sec) => {
    if (!sec) return;
    editableManual.charms = sec.charms || '';
    editableManual.skills = sec.skills || '';
    editableManual.paragon = sec.paragon || '';
    editableManual.warPlans = sec.warPlans || '';
  },
  { immediate: true, deep: true },
);

watch(
  () => studio.advisorState?.pageDrafts,
  (drafts) => {
    if (!drafts) return;
    for (let i = 0; i < 4; i++) {
      if (drafts[i]) {
        draftEdits[i] = drafts[i];
      }
    }
  },
  { immediate: true, deep: true },
);

const activeSectionMeta = computed(
  () => sectionTabs.find((s) => s.key === activeSectionTab.value) ?? sectionTabs[0],
);

const targetSectionText = computed(() => {
  const ts = studio.diagnostics?.targetSections;
  if (!ts) return '';
  return ts[activeSectionTab.value] || '';
});

async function handleSaveManualSections() {
  try {
    await studio.saveManualSections({ ...editableManual });
    toast.success('已保存游戏实机提取资料，下次对比与 AI 提问将直接使用');
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleConfirmDraft(pageIndex: number) {
  try {
    await studio.confirmPageDraft(pageIndex, draftEdits[pageIndex]);
    draftEdits[pageIndex] = '';
    toast.success('已确认追加到游戏提取资料');
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

// AI 诊断控制状态
const detailMode = ref<AdvisorDetailMode>('Comparison');
const focusMode = ref<AdvisorFocusMode>('FullBuild');
const userQuestion = ref('');
const promptPreview = ref('');
const showPromptPreview = ref(false);
const aiBusy = ref(false);
const historyTurns = ref<{ question: string; answer: AdvisorAnswerDto }[]>([]);

const detailOptions: SelectOption[] = [
  { value: 'Summary', label: '精简摘要（省 Token）' },
  { value: 'Comparison', label: '实穿与目标对比（推荐）' },
  { value: 'Evidence', label: '完整证据 + 攻略说明' },
];

const focusOptions: SelectOption[] = [
  { value: 'FullBuild', label: '完整构筑（装备+4系统）' },
  { value: 'SlotOnly', label: '仅聚焦最大短板部位' },
  { value: 'WarPlansOnly', label: '仅聚焦 S16 战争计划' },
];

function buildAdvisorRequestParams() {
  const historyPayload: AdvisorTurnItem[] = historyTurns.value.map((h) => ({
    question: h.question,
    answer: h.answer.text,
  }));
  return {
    presetName: studio.context?.presetName || studio.activePresetName || undefined,
    detail: detailMode.value,
    focus: focusMode.value,
    context: userQuestion.value.trim() || undefined,
    history: historyPayload,
  };
}

async function handleRefreshPromptPreview() {
  try {
    const res = await advisorApi.generatePrompt(buildAdvisorRequestParams());
    promptPreview.value = res.prompt;
    showPromptPreview.value = true;
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleCopyAiPrompt() {
  try {
    const res = await advisorApi.copyPrompt(buildAdvisorRequestParams());
    promptPreview.value = res.prompt;
    toast.success(`已复制完整 AI 提问（${res.charCount} 字符），可直接粘贴到任意 AI`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleCopyGapReport() {
  try {
    await advisorApi.copyGapReport(studio.context?.presetName || undefined);
    toast.success('已复制纯文本装备差距与完善路线报告');
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleOpenChatGpt() {
  try {
    const res = await advisorApi.openChatGpt(buildAdvisorRequestParams());
    toast.success(`已复制提问并打开 ChatGPT${res.desktop ? ' 桌面版' : ' 网页版'}`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleAskCodex() {
  aiBusy.value = true;
  const q = userQuestion.value.trim() || '请根据我的游戏实穿与目标 BD 给出提升顺序与下一步路线';
  try {
    const ans = await advisorApi.askCodex(buildAdvisorRequestParams());
    historyTurns.value.push({ question: q, answer: ans });
    userQuestion.value = '';
    toast.success('已收到 Codex 联网构筑建议');
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  } finally {
    aiBusy.value = false;
  }
}

async function handleAskOpenAi() {
  aiBusy.value = true;
  const q = userQuestion.value.trim() || '请根据我的游戏实穿与目标 BD 给出提升顺序与下一步路线';
  try {
    const ans = await advisorApi.askOpenAi(buildAdvisorRequestParams());
    historyTurns.value.push({ question: q, answer: ans });
    userQuestion.value = '';
    toast.success('已收到 OpenAI API 构筑建议');
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  } finally {
    aiBusy.value = false;
  }
}

function slotStatusBadgeTone(slot: SlotDiagnosticDto): 'success' | 'info' | 'danger' | 'neutral' {
  if (!slot.equippedItem) return 'neutral';
  if (slot.status === 'Solid') return 'success';
  if (slot.status === 'NeedsEnchant') return 'info';
  return 'danger';
}

async function handleSyncOverlay() {
  if (!studio.context?.variantName) return;
  await studio.switchVariant(studio.context.variantName, true);
  toast.success('外站 BD 词缀/威能已同步到游戏浮层过滤');
}
</script>

<template>
  <div class="space-y-4">
    <!-- 区块 A：双来源状态条（游戏提取 vs 外站 BD）与追踪控制台 -->
    <div class="grid grid-cols-1 gap-4 lg:grid-cols-2">
      <!-- 左侧：游戏内实机提取 -->
      <AppCard variant="panel" padding="sm" class="space-y-3 border-edge-strong">
        <header class="flex flex-wrap items-center justify-between gap-2">
          <div class="flex items-center gap-2">
            <span class="flex h-6 w-6 items-center justify-center rounded-sm border border-edge-gold bg-brand-gold-soft text-[11px] leading-[15px] font-bold text-ink-gold">
              实机
            </span>
            <div>
              <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
                我的构筑（游戏内实机提取构筑）
              </h2>
              <p class="text-[11px] leading-[15px] text-ink-muted">
                从游戏悬停录制与页面扫描采集到的当前角色现状
              </p>
            </div>
          </div>

          <AppBadge :tone="studio.isCapturing ? 'warning' : 'success'" size="sm">
            已录 {{ comparisonSlots.filter((s) => Boolean(s.equippedItem)).length }}/{{ comparisonSlots.length || report?.activeSlotCount || 0 }} 件
          </AppBadge>
        </header>

        <div class="flex flex-wrap items-center gap-2">
          <div class="min-w-[180px] flex-1">
            <AppSelect
              :model-value="studio.diagnostics?.activeProfile ?? '默认角色'"
              :options="profileOptions"
              @update:model-value="studio.switchProfile($event)"
            />
          </div>
          <AppButton
            variant="icon"
            size="sm"
            tooltip="新建游戏角色档案"
            @click="showNewProfile = !showNewProfile"
          >
            <UserPlus class="h-4 w-4" />
          </AppButton>
          <AppButton
            :variant="studio.isCapturing ? 'primary' : 'secondary'"
            size="sm"
            @click="studio.toggleCapture()"
          >
            <Radio :class="cn('h-3.5 w-3.5', studio.isCapturing && 'animate-pulse')" />
            <span>{{ studio.isCapturing ? '停止录制装备' : '录制实机装备' }}</span>
          </AppButton>
          <AppButton
            :variant="studio.advisorState?.isScanningPages ? 'primary' : 'secondary'"
            size="sm"
            @click="studio.advisorState?.isScanningPages ? studio.stopPageScan() : studio.startPageScan()"
          >
            <Square v-if="studio.advisorState?.isScanningPages" class="h-3.5 w-3.5" />
            <ScanLine v-else class="h-3.5 w-3.5" />
            <span>{{ studio.advisorState?.isScanningPages ? '停止扫页' : '扫描四页·60秒' }}</span>
          </AppButton>
        </div>

        <div v-if="showNewProfile" class="flex items-center gap-2">
          <AppInput
            v-model="newProfileName"
            placeholder="输入角色名，例如：S16 暴风雪冲层"
            @keyup.enter="handleCreateProfile"
          />
          <AppButton variant="primary" size="sm" @click="handleCreateProfile">创建</AppButton>
        </div>

        <div class="flex flex-wrap items-center justify-between gap-2 rounded-sm border border-edge-subtle bg-surface-2 px-2.5 py-1.5 text-[11px] leading-[15px] text-ink-secondary">
          <span class="truncate">
            {{ studio.advisorState?.scanStatus || '开启「录制实机装备」后在游戏中悬停装备，或「扫描四页」采集护身符/技能/巅峰/战争计划' }}
          </span>
          <span class="shrink-0 tabular-nums text-ink-gold">
            跟点进度 {{ studio.diagnostics?.warPlanProgressCount ?? 0 }} 节点
          </span>
        </div>
      </AppCard>

      <!-- 右侧：外站导入参考 BD -->
      <AppCard variant="panel" padding="sm" class="space-y-3 border-edge-gold">
        <header class="flex flex-wrap items-center justify-between gap-2">
          <div class="flex items-center gap-2">
            <img
              :src="getWebsiteIconUrl(activePresetMeta?.sourceSite || 'D2Core')"
              :alt="activePresetMeta?.sourceSite || 'BD站'"
              class="h-6 w-6 shrink-0 rounded-sm border border-edge-gold bg-surface-0 object-contain p-0.5"
            />
            <div class="min-w-0">
              <h2 class="truncate text-[14px] leading-[20px] font-semibold text-ink-gold">
                目标构筑（外站目标 BD 参考方案）
              </h2>
              <p class="truncate text-[11px] leading-[15px] text-ink-muted" :title="studio.context?.presetName">
                {{ studio.context?.presetName || '尚未选择预设方案' }}
              </p>
            </div>
          </div>

          <AppButton
            :variant="studio.context?.isFilterSynced ? 'secondary' : 'primary'"
            size="sm"
            :loading="studio.switchingVariant"
            @click="handleSyncOverlay"
          >
            <CheckCircle2 v-if="studio.context?.isFilterSynced" class="h-3.5 w-3.5 text-status-success" />
            <span>{{ studio.context?.isFilterSynced ? '已同步浮层过滤' : '一键同步浮层过滤' }}</span>
          </AppButton>
        </header>

        <div class="space-y-1.5">
          <div class="flex items-center justify-between text-[12px] leading-[18px]">
            <span class="text-ink-secondary">当前对标目标成型度</span>
            <span class="font-bold tabular-nums text-ink-gold">
              {{ report?.overallReadinessPercent ?? 0 }}%
            </span>
          </div>
          <div class="h-2.5 w-full overflow-hidden rounded-full border border-edge-subtle bg-surface-0">
            <div
              class="h-full rounded-full bg-status-success transition-[width] duration-200"
              :style="{ width: `${Math.min(100, report?.overallReadinessPercent ?? 0)}%` }"
            />
          </div>
        </div>

        <div class="grid grid-cols-1 gap-2 sm:grid-cols-3">
          <div class="rounded-sm border border-status-danger/45 bg-status-danger/10 p-2 text-[11px] leading-[15px]">
            <p class="flex items-center gap-1 font-semibold text-status-danger">
              <Wrench class="h-3 w-3" />
              <span>#1 最急缺口</span>
            </p>
            <p class="mt-0.5 line-clamp-2 text-ink-secondary">
              {{ report?.worstGapSlot ? `${report.worstGapSlot.slotDisplayName}：${report.worstGapSlot.recommendedAction}` : '录制装备后自动定位最大短板' }}
            </p>
          </div>
          <div class="rounded-sm border border-status-info/45 bg-status-info/10 p-2 text-[11px] leading-[15px]">
            <p class="flex items-center gap-1 font-semibold text-status-info">
              <Sparkles class="h-3 w-3" />
              <span>#2 最优附魔</span>
            </p>
            <p class="mt-0.5 line-clamp-2 text-ink-secondary">
              {{ report?.bestEnchantSlot ? `${report.bestEnchantSlot.slotDisplayName}：${report.bestEnchantSlot.recommendedAction}` : '暂无需秘术师改词缀槽位' }}
            </p>
          </div>
          <div class="rounded-sm border border-edge-gold bg-brand-gold-soft p-2 text-[11px] leading-[15px]">
            <p class="flex items-center gap-1 font-semibold text-ink-gold">
              <Skull class="h-3 w-3" />
              <span>#3 定点暗金首领</span>
            </p>
            <p class="mt-0.5 line-clamp-2 text-ink-secondary">
              {{ report?.priorityBoss ? `${report.priorityBoss.bossName} (${report.priorityBoss.missingUniqueNames.join('、')})` : '目标暗金均已获取或无需首领定向' }}
            </p>
          </div>
        </div>
      </AppCard>
    </div>

    <!-- 区块 B：逐部位实穿 vs 外站目标 并排差距清单与行动指南 -->
    <AppCard variant="panel" padding="sm" class="space-y-3">
      <header class="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 class="text-[14px] leading-[20px] font-semibold text-ink-gold">
            逐部位差距对比与完善步骤（游戏实穿 vs 外站 BD）
          </h2>
          <p class="text-[11px] leading-[15px] text-ink-muted">
            按优先级从高到低排列：先改最容易出质变的部位、洗哪条废词缀、去哪打哪个首领、如何完善至与攻略一致
          </p>
        </div>
        <AppButton variant="secondary" size="sm" @click="handleCopyGapReport">
          <FileText class="h-3.5 w-3.5" />
          <span>复制差距清单报告</span>
        </AppButton>
      </header>

      <div v-if="comparisonSlots.length > 0" class="space-y-2.5">
        <div
          v-for="slot in comparisonSlots"
          :key="slot.slotKey"
          class="grid grid-cols-1 gap-3 rounded-md border border-edge-subtle bg-surface-2 p-3 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.15fr)]"
        >
          <!-- 左：游戏提取实穿 -->
          <div class="space-y-2 border-b border-edge-subtle pb-2.5 lg:border-r lg:border-b-0 lg:pr-3 lg:pb-0">
            <div class="flex items-center justify-between gap-2">
              <div class="flex items-center gap-2">
                <img
                  :src="getTargetSlot(slot.slotKey)?.iconUrl || getSlotIconUrl(slot.slotKey)"
                  :alt="slot.slotDisplayName"
                  class="h-7 w-7 shrink-0 rounded-sm border border-edge-subtle bg-surface-0 object-contain p-0.5"
                />
                <div>
                  <div class="flex items-center gap-1.5">
                    <span class="text-[13px] leading-[20px] font-semibold text-ink-primary">
                      {{ slot.slotDisplayName }}
                    </span>
                    <AppBadge :tone="slotStatusBadgeTone(slot)" size="sm">
                      {{ slot.statusLabel }} · {{ slot.matchFractionText }}
                    </AppBadge>
                  </div>
                  <p class="text-[11px] leading-[15px] text-ink-muted">
                    {{ slot.equippedItem ? `游戏实穿：${slot.equippedItem.aspectOrUniqueName || slot.equippedItem.itemRarity} · ${slot.powerBadgeText}` : '尚未在游戏中悬停录制此部位' }}
                  </p>
                </div>
              </div>

              <div v-if="slot.equippedItem" class="flex shrink-0 items-center gap-1">
                <AppButton
                  variant="icon"
                  size="sm"
                  tooltip="锁定/解锁防覆盖"
                  @click="studio.toggleSlotLock(slot.slotKey)"
                >
                  <Lock v-if="slot.equippedItem.isLocked" class="h-3.5 w-3.5 text-ink-gold" />
                  <LockOpen v-else class="h-3.5 w-3.5" />
                </AppButton>
              </div>
            </div>

            <div v-if="slot.matchedAffixNames.length > 0 || slot.disposableAffixNames.length > 0" class="flex flex-wrap gap-1.5">
              <span
                v-for="m in slot.matchedAffixNames"
                :key="`ok-${m}`"
                class="rounded-sm border border-status-success/45 bg-status-success/10 px-1.5 py-0.5 text-[11px] leading-[15px] text-status-success"
              >
                ✓ 已有：{{ m }}
              </span>
              <span
                v-for="d in slot.disposableAffixNames"
                :key="`disp-${d}`"
                class="rounded-sm border border-status-warning/50 bg-status-warning/10 px-1.5 py-0.5 text-[11px] leading-[15px] text-status-warning"
              >
                ↻ 可洗废词：{{ d }}
              </span>
            </div>
          </div>

          <!-- 右：外站目标 & 要做什么 -->
          <div class="flex flex-col justify-between gap-2">
            <div class="space-y-1.5">
              <div class="flex flex-wrap items-center justify-between gap-2">
                <span class="flex items-center gap-1.5 text-[12px] leading-[18px] font-semibold text-ink-gold">
                  <img
                    :src="getTargetSlot(slot.slotKey)?.aspectIconUrl || getStaticIconUrl('aspect_icon.png')"
                    alt="目标"
                    class="h-4 w-4 shrink-0 object-contain"
                  />
                  目标核心：{{ slot.expectedAspectOrUniqueName || getTargetSlot(slot.slotKey)?.itemName || '核心词缀达标即可' }}
                </span>
                <span v-if="slot.enchantPerRollChancePercent" class="text-[11px] leading-[15px] tabular-nums text-status-info">
                  附魔单次命中约 {{ slot.enchantPerRollChancePercent }}% (词缀池 {{ slot.enchantPoolSize }})
                </span>
              </div>

              <div v-if="slot.missingAffixNames.length > 0" class="flex flex-wrap gap-1">
                <span
                  v-for="miss in slot.missingAffixNames"
                  :key="`miss-${miss}`"
                  class="rounded-sm border border-status-danger/45 bg-status-danger/10 px-1.5 py-0.5 text-[11px] leading-[15px] text-status-danger"
                >
                  ✕ 缺失：{{ miss }}
                </span>
              </div>

              <div
                v-if="getTargetSlot(slot.slotKey)?.horadricText"
                class="flex items-center gap-1.5 text-[11px] leading-[15px] text-ink-gold"
              >
                <img :src="getStaticIconUrl('seasonal_icon.png')" alt="S16" class="h-3.5 w-3.5 shrink-0 object-contain" />
                <span>S16 护身符词条：{{ getTargetSlot(slot.slotKey)?.horadricText }}</span>
              </div>
            </div>

            <div class="flex flex-wrap items-center justify-between gap-2 rounded-sm border border-edge-subtle bg-surface-1 px-2.5 py-1.5 text-[12px] leading-[18px]">
              <span class="font-medium text-ink-primary">
                下一步：{{ slot.recommendedAction }}
              </span>
              <span v-if="slot.targetBossName" class="shrink-0 text-[11px] leading-[15px] text-ink-bronze">
                出处：{{ slot.targetBossName }} · {{ slot.targetBossMaterials }}
              </span>
            </div>
          </div>
        </div>
      </div>

      <AppEmptyState
        v-else
        title="暂未录制任何实机装备"
        description="开启「录制实机装备」后回游戏按 C 逐件悬停装备，系统会自动与外站目标 BD 对比并生成完善方案。"
      />
    </AppCard>

    <!-- 区块 C：四大系统对照与页面 OCR 提取（护身符 / 技能 / 巅峰 / 战争计划） -->
    <AppCard variant="panel" padding="sm" class="space-y-3">
      <header class="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
            四大非装备系统对照与游戏提取（护身符 / 技能 / 巅峰 / 战争计划）
          </h2>
          <p class="text-[11px] leading-[15px] text-ink-muted">
            游戏提取内容可由「扫描四页」自动识别填充，也可手动补充保存，与右侧外站攻略对照后一并发给 AI
          </p>
        </div>

        <div class="flex flex-wrap gap-1.5">
          <button
            v-for="tab in sectionTabs"
            :key="tab.key"
            type="button"
            :class="
              cn(
                'rounded-sm border px-2.5 py-1 text-[12px] leading-[18px] font-medium transition-colors duration-120 cursor-pointer',
                activeSectionTab === tab.key
                  ? 'border-edge-gold-bright bg-brand-gold-soft text-ink-gold'
                  : 'border-edge-subtle bg-surface-2 text-ink-secondary hover:text-ink-primary',
              )
            "
            @click="activeSectionTab = tab.key"
          >
            {{ tab.label }}
          </button>
        </div>
      </header>

      <!-- 若该页有扫描草稿，优先显示核对框 -->
      <div
        v-if="draftEdits[activeSectionMeta.pageIndex]"
        class="space-y-2 rounded-sm border border-edge-gold bg-brand-gold-soft p-2.5"
      >
        <div class="flex items-center justify-between">
          <span class="text-[12px] leading-[18px] font-semibold text-ink-gold">
            扫描草稿待确认 · {{ activeSectionMeta.label }}
          </span>
          <AppButton variant="primary" size="sm" @click="handleConfirmDraft(activeSectionMeta.pageIndex)">
            确认追加到游戏提取
          </AppButton>
        </div>
        <textarea
          v-model="draftEdits[activeSectionMeta.pageIndex]"
          rows="3"
          class="w-full rounded-sm border border-edge-strong bg-surface-0 p-2 text-[12px] leading-[18px] text-ink-primary focus:border-edge-gold focus:outline-none"
        />
      </div>

      <div class="grid grid-cols-1 gap-3 md:grid-cols-2">
        <div class="space-y-1.5">
          <div class="flex items-center justify-between">
            <span class="text-[12px] leading-[18px] font-semibold text-ink-primary">
              游戏内实机提取 · {{ activeSectionMeta.label }}
            </span>
            <AppButton variant="secondary" size="sm" @click="handleSaveManualSections">
              保存实机文本
            </AppButton>
          </div>
          <textarea
            v-model="editableManual[activeSectionTab]"
            rows="4"
            placeholder="使用上方「扫描四页」自动识别，或手动粘贴当前游戏内状态..."
            class="w-full rounded-sm border border-edge-strong bg-surface-0 p-2.5 text-[12px] leading-[18px] text-ink-primary placeholder:text-ink-muted focus:border-edge-gold focus:outline-none"
          />
        </div>

        <div class="space-y-1.5">
          <span class="block text-[12px] leading-[18px] font-semibold text-ink-gold">
            外站目标方案 · {{ activeSectionMeta.label }}
          </span>
          <pre
            class="h-[112px] overflow-y-auto whitespace-pre-wrap rounded-sm border border-edge-subtle bg-surface-2 p-2.5 font-sans text-[12px] leading-[18px] text-ink-secondary"
          >{{ targetSectionText || '当前目标 BD 未单独导出该部分明细，请切到对应页签查看可视化方案。' }}</pre>
        </div>
      </div>
    </AppCard>

    <!-- 区块 D：发给 AI 构筑顾问诊断中心 -->
    <AppCard variant="panel" padding="sm" class="space-y-3 border-edge-gold">
      <header class="flex flex-wrap items-center justify-between gap-2">
        <div class="flex items-center gap-2">
          <Bot class="h-5 w-5 text-ink-gold" />
          <div>
            <h2 class="text-[14px] leading-[20px] font-semibold text-ink-gold">
              发给 AI 构筑对比与提升路线诊断
            </h2>
            <p class="text-[11px] leading-[15px] text-ink-muted">
              打包「游戏实穿快照 + 4 页实机提取 + 战争计划跟点 + 外站目标 BD」一键发给 ChatGPT / Codex / OpenAI 给出可执行完善路线
            </p>
          </div>
        </div>

        <div class="flex items-center gap-1.5">
          <AppBadge :tone="studio.advisorState?.hasCodex ? 'success' : 'neutral'" size="sm">
            Codex {{ studio.advisorState?.hasCodex ? '就绪' : '未检测到' }}
          </AppBadge>
          <AppBadge :tone="studio.advisorState?.hasOpenAi ? 'success' : 'neutral'" size="sm">
            OpenAI API {{ studio.advisorState?.hasOpenAi ? '就绪' : '未配置' }}
          </AppBadge>
        </div>
      </header>

      <div class="grid grid-cols-1 gap-2 sm:grid-cols-2 lg:grid-cols-[200px_200px_1fr]">
        <AppSelect v-model="detailMode" :options="detailOptions" />
        <AppSelect v-model="focusMode" :options="focusOptions" />
        <AppInput
          v-model="userQuestion"
          placeholder="补充提问：例如「目前只有 2 次精造，优先做哪件或先洗哪个词缀？」"
          @keyup.enter="handleAskCodex"
        />
      </div>

      <div class="flex flex-wrap items-center gap-2">
        <AppButton variant="primary" size="sm" @click="handleCopyAiPrompt">
          <ClipboardCopy class="h-3.5 w-3.5" />
          <span>复制完整 AI 提问</span>
        </AppButton>
        <AppButton variant="secondary" size="sm" @click="handleOpenChatGpt">
          <ExternalLink class="h-3.5 w-3.5" />
          <span>复制并打开 ChatGPT</span>
        </AppButton>
        <AppButton variant="secondary" size="sm" :loading="aiBusy" @click="handleAskCodex">
          <Send class="h-3.5 w-3.5 text-ink-gold" />
          <span>Codex 联网诊断</span>
        </AppButton>
        <AppButton variant="secondary" size="sm" :loading="aiBusy" @click="handleAskOpenAi">
          <Sparkles class="h-3.5 w-3.5 text-status-info" />
          <span>OpenAI API 诊断</span>
        </AppButton>
        <AppButton variant="ghost" size="sm" @click="handleRefreshPromptPreview">
          <FileText class="h-3.5 w-3.5" />
          <span>{{ showPromptPreview ? '刷新提示词预览' : '预览发给 AI 的内容' }}</span>
        </AppButton>
      </div>

      <div v-if="showPromptPreview && promptPreview" class="space-y-1">
        <div class="flex items-center justify-between text-[11px] leading-[15px] text-ink-muted">
          <span>提示词正文预览（共 {{ promptPreview.length }} 字符）</span>
          <button
            type="button"
            class="text-ink-gold hover:underline cursor-pointer"
            @click="showPromptPreview = false"
          >
            收起预览
          </button>
        </div>
        <pre class="max-h-[200px] overflow-y-auto whitespace-pre-wrap rounded-sm border border-edge-subtle bg-surface-0 p-2.5 text-[11px] leading-[16px] text-ink-secondary">{{ promptPreview }}</pre>
      </div>

      <!-- 多轮对话回答区 -->
      <div v-if="historyTurns.length > 0" class="space-y-2.5 border-t border-edge-subtle pt-3">
        <div
          v-for="(turn, ti) in historyTurns"
          :key="ti"
          class="space-y-2 rounded-sm border border-edge-subtle bg-surface-2 p-3"
        >
          <p class="text-[12px] leading-[18px] font-semibold text-ink-gold">
            [提问 {{ ti + 1 }}] {{ turn.question }}
          </p>
          <pre class="whitespace-pre-wrap font-sans text-[12px] leading-[19px] text-ink-primary">{{ turn.answer.text }}</pre>
          <div v-if="turn.answer.sources.length > 0" class="flex flex-wrap gap-2 pt-1 text-[11px] leading-[15px] text-status-info">
            <span v-for="(src, si) in turn.answer.sources" :key="si" class="truncate underline">
              {{ src.url }}
            </span>
          </div>
        </div>
      </div>
    </AppCard>
  </div>
</template>
