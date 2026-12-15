<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { useRoute } from 'vue-router';
import {
  Bot,
  CheckCircle2,
  PanelRightOpen,
  Radio,
  RefreshCw,
} from 'lucide-vue-next';
import {
  AppButton,
  AppCard,
  AppEmptyState,
  AppSelect,
  AppSkeleton,
  AppTabs,
} from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { cn } from '@/lib/cn';
import { getClassIconUrl, getWebsiteIconUrl } from '@/lib/staticAssets';
import { type StudioTabKey, useStudioStore } from '@/stores/studio';
import AffixChecklistTab from './AffixChecklistTab.vue';
import CompareAiTab from './CompareAiTab.vue';
import GuideTab from './GuideTab.vue';
import LiveSnapshotDrawer from './LiveSnapshotDrawer.vue';
import OverviewTab from './OverviewTab.vue';
import ParagonTab from './ParagonTab.vue';
import SkillsTab from './SkillsTab.vue';
import WarPlanTab from './WarPlanTab.vue';

const route = useRoute();
const studio = useStudioStore();
const toast = useToast();

const skillsTabRef = ref<InstanceType<typeof SkillsTab> | null>(null);
const checklistTabRef = ref<InstanceType<typeof AffixChecklistTab> | null>(null);

const tabs: { value: StudioTabKey; label: string }[] = [
  { value: 'overview', label: '1 总览' },
  { value: 'skills', label: '2 技能' },
  { value: 'paragon', label: '3 巅峰' },
  { value: 'warplan', label: '4 战争计划' },
  { value: 'guide', label: '5 攻略说明' },
  { value: 'affixes', label: '6 词缀清单' },
  { value: 'compare', label: '7 我的构筑对比 & AI' },
];

const presetOptions = computed(() =>
  studio.presets.map((p) => ({
    value: p.name,
    label: p.name,
  })),
);

const variantOptions = computed(() =>
  (studio.context?.variants ?? []).map((v) => ({
    value: v.name,
    label: v.name,
  })),
);

const classDotClass = computed(() => {
  switch (studio.context?.classShortCode) {
    case 'druid':
      return 'bg-class-druid';
    case 'barb':
      return 'bg-class-barbarian';
    case 'rogue':
      return 'bg-class-rogue';
    case 'necro':
      return 'bg-class-necromancer';
    case 'spiritborn':
      return 'bg-class-spiritborn';
    case 'paladin':
      return 'bg-class-paladin';
    case 'warlock':
      return 'bg-class-warlock';
    default:
      return 'bg-class-sorcerer';
  }
});

async function handlePresetChange(name: string) {
  await studio.activatePreset(name);
  toast.success(`已同步拾取过滤预设：${name}`);
}

async function handleVariantChange(variantName: string) {
  await studio.switchVariant(variantName, true);
  toast.success(`已切换阶段：${variantName}`);
}

async function handleSyncFilter() {
  if (!studio.context?.variantName) return;
  await studio.switchVariant(studio.context.variantName, true);
  toast.success('当前构筑词缀已同步到游戏内拾取过滤');
}

function handleKeyDown(e: KeyboardEvent) {
  const target = e.target as HTMLElement | null;
  const tag = target?.tagName?.toLowerCase();
  const inInput = tag === 'input' || tag === 'textarea' || tag === 'select' || Boolean(target?.isContentEditable);

  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'f') {
    e.preventDefault();
    if (studio.activeTab === 'skills') {
      skillsTabRef.value?.focusSearch();
      return;
    }
    studio.activeTab = 'affixes';
    setTimeout(() => checklistTabRef.value?.focusSearch(), 40);
    return;
  }

  if (inInput || e.ctrlKey || e.metaKey || e.altKey) return;

  const idx = Number(e.key) - 1;
  if (idx >= 0 && idx < tabs.length) {
    studio.activeTab = tabs[idx].value;
  }
}

function applyQueryOverrides() {
  if (route.path === '/my-build') {
    studio.activeTab = 'compare';
    return;
  }

  const qTab = typeof route.query.tab === 'string' ? route.query.tab : '';
  if (tabs.some((t) => t.value === qTab)) {
    studio.activeTab = qTab as StudioTabKey;
  } else if (route.path === '/') {
    studio.activeTab = 'overview';
  }
  if (route.query.drawer === '1' || route.query.drawer === 'true') {
    studio.drawerOpen = true;
  }
}

watch(() => [route.path, route.query], applyQueryOverrides);

onMounted(() => {
  applyQueryOverrides();
  studio.initRealtimeListeners();
  void studio.initialize();
  window.addEventListener('keydown', handleKeyDown);
});

onBeforeUnmount(() => {
  window.removeEventListener('keydown', handleKeyDown);
  studio.disposeRealtimeListeners();
});
</script>

<template>
  <div class="mx-auto max-w-[1440px] space-y-3 p-3.5">
    <!-- 顶部单行极简伴侣条 -->
    <AppCard variant="panel" padding="sm" class="flex flex-wrap items-center justify-between gap-2.5">
      <div class="flex min-w-0 flex-wrap items-center gap-2">
        <div class="flex items-center gap-1.5 rounded-sm border border-edge-subtle bg-surface-2 px-2 py-1">
          <img
            :src="studio.context?.classIconUrl || getClassIconUrl(studio.context?.classShortCode || studio.context?.classKey)"
            :alt="studio.context?.className ?? '职业'"
            class="h-4 w-4 shrink-0 object-contain"
          />
          <span :class="cn('h-2 w-2 rounded-full', classDotClass)" />
          <span class="text-[12px] leading-[18px] font-semibold text-ink-primary">
            {{ studio.context?.className ?? '巫师' }}
          </span>
        </div>

        <div class="flex items-center gap-1.5 rounded-sm border border-edge-gold/70 bg-brand-gold-soft px-2 py-1">
          <img
            :src="getWebsiteIconUrl(studio.activePresetSummary?.sourceSite || 'D2Core')"
            :alt="studio.activePresetSummary?.sourceSite || 'D2Core'"
            class="h-4 w-4 shrink-0 object-contain"
          />
          <span class="text-[11px] leading-[15px] font-semibold text-ink-gold">目标 BD</span>
        </div>

        <div class="w-[240px] sm:w-[290px]">
          <AppSelect
            :model-value="studio.activePresetName"
            :options="presetOptions"
            placeholder="选择目标构筑预设"
            @update:model-value="handlePresetChange"
          />
        </div>

        <AppButton
          :variant="studio.context?.isFilterSynced ? 'secondary' : 'primary'"
          size="sm"
          :loading="studio.switchingVariant"
          @click="handleSyncFilter"
        >
          <CheckCircle2
            v-if="studio.context?.isFilterSynced"
            class="h-3.5 w-3.5 text-status-success"
          />
          <span>{{ studio.context?.isFilterSynced ? '过滤已同步' : '一键同步过滤' }}</span>
        </AppButton>
      </div>

      <div class="flex flex-wrap items-center gap-2">
        <div v-if="variantOptions.length > 0" class="w-[168px]">
          <AppSelect
            :model-value="studio.context?.variantName"
            :options="variantOptions"
            placeholder="切换变体阶段"
            @update:model-value="handleVariantChange"
          />
        </div>

        <AppButton
          :variant="studio.isCapturing ? 'primary' : 'secondary'"
          size="sm"
          @click="studio.toggleCapture()"
        >
          <Radio :class="cn('h-3.5 w-3.5', studio.isCapturing && 'animate-pulse')" />
          <span class="tabular-nums">
            {{ studio.isCapturing ? '录制中' : '录制我的装备' }}
            ({{ studio.context?.capturedSlotCount ?? 0 }}/{{ studio.context?.activeSlotCount ?? 0 }})
          </span>
        </AppButton>

        <AppButton
          :variant="studio.activeTab === 'compare' ? 'primary' : 'secondary'"
          size="sm"
          @click="studio.activeTab = 'compare'"
        >
          <Bot class="h-3.5 w-3.5 text-ink-gold" />
          <span>我的构筑 & AI</span>
        </AppButton>

        <AppButton
          variant="secondary"
          size="sm"
          @click="studio.drawerOpen = !studio.drawerOpen"
        >
          <PanelRightOpen class="h-3.5 w-3.5" />
          <span class="tabular-nums">
            实机对比 ({{ studio.context?.overallReadinessPercent ?? 0 }}%)
          </span>
        </AppButton>

        <AppButton
          variant="icon"
          size="sm"
          tooltip="刷新构筑上下文"
          :loading="studio.loading"
          @click="studio.initialize()"
        >
          <RefreshCw class="h-3.5 w-3.5" />
        </AppButton>
      </div>
    </AppCard>

    <!-- 加载骨架屏 -->
    <div v-if="studio.loading && !studio.context" class="space-y-3">
      <AppSkeleton variant="card" />
      <AppSkeleton variant="card" />
    </div>

    <AppEmptyState
      v-else-if="!studio.context"
      title="暂未读取到构筑方案"
      description="请在 BD 大厅导入暗黑核构筑，或检查 Config/AffixPresets-v2.json。"
      action-label="重新加载"
      @action="studio.initialize()"
    />

    <!-- 6 页签工作区 -->
    <AppTabs
      v-else
      v-model="studio.activeTab"
      :items="tabs"
      variant="underline"
    >
      <template #overview>
        <OverviewTab
          :context="studio.context"
          :diagnostics="studio.diagnostics"
          :is-capturing="studio.isCapturing"
          :source-site="studio.activePresetSummary?.sourceSite || 'D2Core'"
          :switching-variant="studio.switchingVariant"
          @select-slot="studio.openSlotInDrawer($event)"
          @jump-paragon="studio.jumpToParagonBoard($event)"
          @switch-variant="handleVariantChange"
          @toggle-capture="studio.toggleCapture()"
          @open-compare="studio.activeTab = 'compare'"
        />
      </template>

      <template #skills>
        <SkillsTab
          ref="skillsTabRef"
          :skills="studio.context.skills"
          :expertise="studio.context.expertise"
        />
      </template>

      <template #paragon>
        <ParagonTab
          v-model:selected-board-key="studio.focusedParagonBoardKey"
          :paragon="studio.context.paragon"
          :checked-nodes="studio.checkedParagonNodes"
          @toggle-check="studio.toggleParagonNodeChecked($event.boardKey, $event.row, $event.col)"
        />
      </template>

      <template #warplan>
        <WarPlanTab
          :war-plan="studio.context.warPlan"
          :mercenary="studio.context.mercenary"
          @save-progress="studio.saveWarPlanProgress($event.treeKey, $event.history)"
        />
      </template>

      <template #guide>
        <GuideTab
          :guide="studio.context.guide"
          :skill-lookup="studio.context.skills.skillLookup"
        />
      </template>

      <template #affixes>
        <AffixChecklistTab
          ref="checklistTabRef"
          :slots="studio.context.affixChecklist"
          @open-slot="studio.openSlotInDrawer($event)"
        />
      </template>

      <template #compare>
        <CompareAiTab />
      </template>
    </AppTabs>

    <!-- 右侧滑出式实机对比抽屉 -->
    <LiveSnapshotDrawer />
  </div>
</template>
