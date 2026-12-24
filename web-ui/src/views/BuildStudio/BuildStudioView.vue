<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import {
  PanelRightOpen,
  Radio,
  RefreshCw,
} from 'lucide-vue-next';
import {
  AppButton,
  AppEmptyState,
  AppSelect,
  AppSkeleton,
  AppTabs,
} from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { cn } from '@/lib/cn';
import { getClassIconUrl } from '@/lib/staticAssets';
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
const router = useRouter();
const studio = useStudioStore();
const toast = useToast();
const originalOverview = ref(false);
const studioTitle = computed(() => route.path === '/my-build' ? '我的构筑'
  : studio.context?.buildTitle || studio.context?.presetName || '目标构筑');

const skillsTabRef = ref<InstanceType<typeof SkillsTab> | null>(null);
const checklistTabRef = ref<InstanceType<typeof AffixChecklistTab> | null>(null);

const tabs: { value: StudioTabKey; label: string }[] = [
  { value: 'overview', label: '1 总览' },
  { value: 'skills', label: '2 技能' },
  { value: 'paragon', label: '3 巅峰' },
  { value: 'warplan', label: '4 战争计划' },
  { value: 'guide', label: '5 攻略说明' },
  { value: 'affixes', label: '6 词缀清单' },
];

const presetOptions = computed(() => {
  const options = new Map<string, { value: string; label: string }>();
  for (const p of studio.presets) {
    const grouped = (p.sourceStageId || p.sourceSite === 'D2Core') && p.sourceBuildId && p.sourceVariantName;
    const key = grouped ? `${p.sourceSite}:${p.sourceBuildId}` : `preset:${p.name}`;
    if (!options.has(key) || p.name === studio.activePresetName || (p.isLastUsedStage && options.get(key)?.value !== studio.activePresetName)) {
      options.set(key, {
        value: p.name,
        label: grouped && p.name.endsWith(` - ${p.sourceVariantName}`)
          ? p.name.slice(0, -p.sourceVariantName.length - 3) : p.name,
      });
    }
  }
  return [...options.values()];
});

const variantOptions = computed(() =>
  (studio.context?.variants ?? []).map((v) => ({
    value: v.id ?? v.name,
    label: v.name,
  })),
);

async function handlePresetChange(name: string) {
  try {
    await studio.activatePreset(name);
    toast.success(`已选择「${name}」`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleVariantChange(value: string) {
  const stage = studio.context?.variants.find(candidate => (candidate.id ?? candidate.name) === value);
  if (studio.switchingVariant || !stage || stage.isSelected) return;
  try {
    await studio.switchVariant(stage.name, true, stage.id);
    toast.success(`已切换到「${stage.name}」`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function toggleFilter() {
  try {
    await studio.setFilterPaused(!studio.context?.filterPaused);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleSyncFilter() {
  if (studio.context?.presetName) await handlePresetChange(studio.context.presetName);
}

function updateStageProgress(progress: { completedSlots: string[]; favorite: boolean }) {
  if (!studio.context) return;
  const selected = studio.context.variants.find(stage => stage.isSelected);
  if (selected) selected.favorite = progress.favorite;
  studio.context = { ...studio.context, ...progress };
}

function handleKeyDown(e: KeyboardEvent) {
  const target = e.target as HTMLElement | null;
  const tag = target?.tagName?.toLowerCase();
  const inInput = tag === 'input' || tag === 'textarea' || tag === 'select' || Boolean(target?.isContentEditable);

  if (route.path === '/my-build') return;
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
    <header class="flex min-h-14 flex-wrap items-center justify-between gap-2 py-1 xl:min-h-[62px] xl:flex-nowrap">
      <div class="flex min-w-0 flex-1 items-center gap-3">
        <img
          v-if="studio.context?.classKey"
          :src="studio.context.classIconUrl || getClassIconUrl(studio.context.classShortCode || studio.context.classKey)"
          alt="" class="hidden h-11 w-11 shrink-0 object-contain lg:block"
          @error="($event.target as HTMLImageElement).hidden = true"
        />
        <div class="min-w-0">
          <p class="truncate text-[12px] text-ink-secondary">
            {{ studio.context?.className }}<span v-if="studio.context?.variantName"> / {{ studio.context.variantName }}</span>
          </p>
          <h1 class="min-w-0 truncate text-[17px] font-semibold xl:text-[20px]" :title="studioTitle">
            <AppSelect
              v-if="presetOptions.length > 1 && route.path !== '/my-build'"
              :model-value="studio.activePresetName" :options="presetOptions"
              :disabled="studio.switchingVariant"
              class="h-auto w-auto max-w-full justify-start border-transparent bg-transparent px-0 text-[17px] font-semibold xl:text-[20px]"
              label="选择目标构筑" @update:model-value="handlePresetChange"
            >
              <template #value><span class="min-w-0 truncate">{{ studioTitle }}</span></template>
            </AppSelect>
            <span v-else>{{ studioTitle }}</span>
          </h1>
        </div>
      </div>
      <div class="flex min-w-0 flex-wrap items-center gap-1">
        <div v-if="variantOptions.length > 1 && studio.activeTab !== 'compare'" class="w-[132px]" :class="{ 'xl:hidden': studio.activeTab === 'overview' && !originalOverview }">
          <AppSelect
            :model-value="studio.context?.variants.find(stage => stage.isSelected)?.id ?? studio.context?.variantName"
            :options="variantOptions"
            :disabled="studio.switchingVariant"
            label="切换构筑阶段" placeholder="切换构筑阶段"
            @update:model-value="handleVariantChange"
          />
        </div>

        <AppButton
          v-if="studio.context?.presetName && !studio.context?.isFilterSynced"
          variant="primary"
          size="sm"
          :loading="studio.switchingVariant"
          @click="handleSyncFilter"
        >
          一键同步过滤
        </AppButton>
        <AppButton v-if="studio.activeTab === 'overview'" variant="secondary" size="sm" @click="originalOverview = !originalOverview">
          {{ originalOverview ? '新版总览' : '原版总览' }}
        </AppButton>
        <AppButton v-if="studio.context?.presetName" variant="secondary" size="sm" @click="toggleFilter">
          {{ studio.context.filterPaused ? '恢复过滤' : '禁用过滤' }}
        </AppButton>
        <AppButton
          :variant="studio.isCapturing ? 'ghost' : 'secondary'"
          size="sm"
          @click="studio.toggleCapture()"
        >
          <Radio :class="cn('h-3.5 w-3.5', studio.isCapturing && 'animate-pulse')" />
          <span class="tabular-nums">
            {{ studio.isCapturing ? '录制中' : '录制装备' }}
            ({{ studio.context?.capturedSlotCount ?? 0 }}/{{ studio.context?.activeSlotCount ?? 0 }})
          </span>
        </AppButton>

        <AppButton
          variant="primary"
          size="sm"
          @click="studio.drawerOpen = !studio.drawerOpen"
        >
          <PanelRightOpen class="h-3.5 w-3.5" />
          <span class="tabular-nums">
            装备对比 ({{ studio.context?.overallReadinessPercent ?? 0 }}%)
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
    </header>

    <!-- 加载骨架屏 -->
    <div v-if="studio.loading && !studio.context" class="space-y-3">
      <AppSkeleton variant="card" />
      <AppSkeleton variant="card" />
    </div>

    <AppEmptyState
      v-else-if="!studio.context"
      title="暂未读取到构筑方案"
      description="请在 BD 大厅导入构筑并选择分支。"
      action-label="重新加载"
      @action="studio.initialize()"
    />

    <template v-else-if="studio.activeTab === 'compare'">
      <div class="flex flex-wrap items-center gap-3 rounded-md border border-edge-subtle bg-surface-1 p-3">
        <div class="min-w-0 flex-1">
          <h2 class="text-[14px] font-semibold text-ink-primary">当前目标构筑</h2>
          <p v-if="!studio.activePresetName" class="text-[12px] text-ink-secondary">未启动构筑</p>
        </div>
        <AppSelect
          v-if="presetOptions.length" label="切换目标构筑" placeholder="选择构筑"
          :model-value="studio.activePresetName" :options="presetOptions" :disabled="studio.switchingVariant"
          class="w-[190px]" @update:model-value="handlePresetChange"
        />
        <AppSelect
          v-if="variantOptions.length > 1" label="切换构筑阶段" placeholder="选择构筑阶段"
          :model-value="studio.context.variants.find(stage => stage.isSelected)?.id ?? studio.context.variantName"
          :options="variantOptions" :disabled="studio.switchingVariant"
          class="w-[156px]" @update:model-value="handleVariantChange"
        />
        <AppButton variant="ghost" size="sm" @click="router.push(studio.activePresetName ? '/' : '/hub')">
          {{ studio.activePresetName ? '查看目标构筑' : '打开 BD 大厅' }}
        </AppButton>
      </div>
      <CompareAiTab />
    </template>

    <AppEmptyState
      v-else-if="!studio.context.presetName && studio.context.filterPaused"
      description="当前没有启动的构筑阶段。"
      action-label="打开 BD 大厅"
      @action="router.push('/hub')"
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
          :original="originalOverview"
          :switching="studio.switchingVariant"
          @switch-stage="handleVariantChange"
          @skills="studio.activeTab = 'skills'"
          @paragon="studio.activeTab = 'paragon'"
          @affixes="studio.activeTab = 'affixes'"
          @progress-updated="updateStageProgress"
          @select-slot="studio.openSlotInDrawer($event)"
          @jump-paragon="studio.jumpToParagonBoard($event)"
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
    </AppTabs>

    <!-- 右侧滑出式实机对比抽屉 -->
    <LiveSnapshotDrawer />
  </div>
</template>
