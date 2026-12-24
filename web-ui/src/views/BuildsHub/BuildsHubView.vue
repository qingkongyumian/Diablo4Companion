<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import {
  Download,
  ExternalLink,
  Filter,
  FolderPlus,
  Globe,
  KeyRound,
  Layers,
  Pencil,
  RefreshCw,
  Share2,
  Swords,
  Trash2,
} from 'lucide-vue-next';
import {
  AppBadge,
  AppButton,
  AppCard,
  AppDrawer,
  AppSelect,
  AppEmptyState,
  AppInput,
  AppModal,
  AppSearchInput,
  AppSkeleton,
} from '@/components/ui';
import { useToast } from '@/composables/useToast';
import type { CommunityStageDto, LocalCommunityBuildDto, PresetSummary } from '@/api/types';
import { cn } from '@/lib/cn';
import { getWebsiteIconUrl } from '@/lib/staticAssets';
import { useHubStore, type HubSection } from '@/stores/hub';
import ShareCodeModal from './ShareCodeModal.vue';

const router = useRouter();
const toast = useToast();
const hub = useHubStore();

const presetSearchRef = ref<InstanceType<typeof AppSearchInput> | null>(null);

// Share Code modal
const shareModalOpen = ref(false);
const shareModalMode = ref<'export' | 'import'>('import');
const sharePresetName = ref('');
const shareInitialCode = ref('');
const shareLoading = ref(false);
const shareError = ref<string | null>(null);

// Create preset modal
const createModalOpen = ref(false);
const newPresetName = ref('');
const copyFromPreset = ref('');

// Rename modal
const renameModalOpen = ref(false);
const renameOldName = ref('');
const renameNewName = ref('');

// Delete confirm modal (danger)
const deleteModalOpen = ref(false);
const deleteTargets = ref<string[]>([]);
const deleteTargetName = ref('');
const cacheToRemove = ref<LocalCommunityBuildDto | null>(null);
const selectedGroupKey = ref('');
const stagePicker = ref<LocalCommunityBuildDto | null>(null);
const selectedStageIds = ref<string[]>([]);
const startStageId = ref('');

interface LibraryRow {
  id: string;
  label: string;
  preset: PresetSummary;
  stage?: CommunityStageDto;
}
interface LibraryGroup {
  key: string;
  name: string;
  source: string;
  rows: LibraryRow[];
  build?: LocalCommunityBuildDto;
}

const groupKey = (build: LocalCommunityBuildDto) => JSON.stringify([build.source, build.id]);
const groups = computed(() => {
  const assigned = new Set<string>();
  const result: LibraryGroup[] = [];
  for (const build of hub.hubData?.localBuilds ?? []) {
    const rows = (build.stages ?? []).flatMap(stage => {
      const preset = hub.presets.find(entry => entry.name === stage.presetName);
      if (!preset) return [];
      assigned.add(preset.name);
      return [{ id: stage.id, label: stage.name, preset, stage }];
    });
    if (rows.length) result.push({ key: groupKey(build), name: build.name, source: build.sourceName, rows, build });
  }
  for (const preset of hub.presets) {
    if (assigned.has(preset.name)) continue;
    result.push({
      key: JSON.stringify(['preset', preset.name]), name: preset.name, source: preset.sourceSite || '本地',
      rows: [{ id: preset.name, label: preset.sourceVariantName || preset.name, preset }],
    });
  }
  return result;
});
const visibleGroups = computed(() => {
  const query = hub.presetQuery.trim().toLowerCase();
  return groups.value.filter(group => [group.name, group.source,
    ...group.rows.flatMap(row => [row.label, row.preset.name, row.preset.className]),
  ].some(text => text.toLowerCase().includes(query)));
});
const selectedGroup = computed(() => visibleGroups.value.find(group => group.key === selectedGroupKey.value) ??
  visibleGroups.value.find(group => group.rows.some(row => row.preset.isActive)) ?? visibleGroups.value[0]);
const recentRow = computed(() => {
  const group = selectedGroup.value;
  return group?.rows.find(row => row.preset.isActive)
    ?? group?.rows.find(row => row.id === group.build?.lastStageId)
    ?? group?.rows[0];
});
const startOptions = computed(() => (stagePicker.value?.stages ?? [])
  .filter(stage => selectedStageIds.value.includes(stage.id))
  .map(stage => ({ value: stage.id, label: stage.name })));
watch(startOptions, options => {
  if (!options.some(option => option.value === startStageId.value)) startStageId.value = options[0]?.value ?? '';
});

let detectTimer: ReturnType<typeof setTimeout> | null = null;

const sectionItems = computed<{ key: HubSection; label: string; count: number }[]>(() => [
  { key: 'presets', label: '我的方案库', count: groups.value.length },
  { key: 'import', label: '社区导入', count: hub.hubData?.portals.length ?? 0 },
]);

function handleGlobalKeyDown(e: KeyboardEvent) {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'f') {
    if (hub.section === 'presets') {
      e.preventDefault();
      presetSearchRef.value?.focus();
    }
  }
}

onMounted(() => {
  hub.initEventListeners();
  void hub.loadAll();
  window.addEventListener('keydown', handleGlobalKeyDown);
});

onBeforeUnmount(() => {
  if (detectTimer) clearTimeout(detectTimer);
  window.removeEventListener('keydown', handleGlobalKeyDown);
  hub.disposeEventListeners();
});

async function openStage(row: LibraryRow, group: LibraryGroup, destination = '/') {
  if (applyingStage.value) return;
  applyingStage.value = true;
  try {
    if (group.build && row.stage && destination === '/') {
      await hub.importStages(group.build.source, group.build.id, [row.id], row.id);
    } else {
      await hub.activatePreset(row.preset.name);
    }
    await router.push(destination);
    if (destination === '/') toast.success(`已启动「${row.label}」`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  } finally {
    applyingStage.value = false;
  }
}

function openImportShareModal() {
  shareModalMode.value = 'import';
  sharePresetName.value = '';
  shareInitialCode.value = '';
  shareError.value = null;
  shareModalOpen.value = true;
}

async function openExportShareModal(name: string) {
  shareModalMode.value = 'export';
  sharePresetName.value = name;
  shareError.value = null;
  shareLoading.value = true;
  shareInitialCode.value = '';
  shareModalOpen.value = true;
  try {
    shareInitialCode.value = await hub.exportShareCode(name);
  } catch (err) {
    shareError.value = err instanceof Error ? err.message : String(err);
  } finally {
    shareLoading.value = false;
  }
}

async function handleImportShareCode(payload: { code: string; customName?: string }) {
  shareLoading.value = true;
  shareError.value = null;
  try {
    const importedName = await hub.importShareCode(payload.code, payload.customName);
    shareModalOpen.value = false;
    toast.success(`已导入并启用分享码方案「${importedName}」`);
  } catch (err) {
    shareError.value = err instanceof Error ? err.message : String(err);
  } finally {
    shareLoading.value = false;
  }
}

function openCreateModal() {
  newPresetName.value = '';
  copyFromPreset.value = '';
  createModalOpen.value = true;
}

async function confirmCreatePreset() {
  const name = newPresetName.value.trim();
  if (!name) {
    toast.warning('请输入方案名称');
    return;
  }
  try {
    const created = await hub.createPreset(name, copyFromPreset.value || undefined);
    createModalOpen.value = false;
    toast.success(`已新建并启用方案「${created}」`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

function openRenameModal(name: string) {
  renameOldName.value = name;
  renameNewName.value = name;
  renameModalOpen.value = true;
}

async function confirmRenamePreset() {
  const next = renameNewName.value.trim();
  if (!next) {
    toast.warning('新方案名称不能为空');
    return;
  }
  try {
    await hub.renamePreset(renameOldName.value, next);
    renameModalOpen.value = false;
    toast.success(`已重命名为「${next}」`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

function openDeleteModal(name: string, names: string[]) {
  deleteTargetName.value = name;
  deleteTargets.value = names;
  deleteModalOpen.value = true;
}

async function confirmDeletePreset() {
  if (applyingStage.value) return;
  applyingStage.value = true;
  try {
    await hub.deletePresets(deleteTargets.value);
    deleteModalOpen.value = false;
    toast.info(`已删除「${deleteTargetName.value}」`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  } finally {
    applyingStage.value = false;
  }
}

async function confirmRemoveCache() {
  if (!cacheToRemove.value || applyingStage.value) return;
  const build = cacheToRemove.value;
  applyingStage.value = true;
  try {
    await hub.removeLocalBuild(build.source, build.id);
    cacheToRemove.value = null;
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  } finally {
    applyingStage.value = false;
  }
}

async function toggleFilter() {
  try {
    await hub.setFilterPaused(!hub.filterPaused);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

function handleUrlInputChange(val: string) {
  hub.importUrlInput = val;
  hub.detectedUrl = null;
  hub.importMessage = '';
  if (detectTimer) clearTimeout(detectTimer);
  detectTimer = setTimeout(() => {
    void hub.detectUrl(val);
  }, 150);
}

async function handleDownloadByUrl(launch: boolean) {
  try {
    const res = await hub.startDownload(undefined, launch);
    if (res.activePresetName) {
      hub.section = 'presets';
      await router.push('/');
      toast.success(`已启用「${res.activePresetName}」`);
      return;
    }
    const downloaded = hub.hubData?.localBuilds.find(build =>
      build.source === res.source && (build.id.toLowerCase() === res.displayId.toLowerCase() ||
        build.url?.replace(/\/$/, '') === res.importTarget.replace(/\/$/, '')));
    if (downloaded?.stages?.length) openPicker(downloaded);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function refreshCommunityBuild(build: LocalCommunityBuildDto) {
  try {
    const result = await hub.refreshBuild(build.source, build.id);
    if (result.status === 'updated' || result.status === 'current') toast.success(result.message);
    else toast.warning(result.message);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

const applyingStage = ref(false);

async function handleCreateFromLocalVariant(source: string, buildId: string, variantName: string) {
  if (applyingStage.value) return;
  applyingStage.value = true;
  try {
    const presetName = await hub.createPresetFromLocalBuild(source, buildId, variantName);
    await router.push('/');
    toast.success(`已启用「${presetName}」的「${variantName}」阶段`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  } finally {
    applyingStage.value = false;
  }
}

async function handleSyncRemote() {
  const msg = await hub.syncRemoteData();
  toast.info(msg);
}


function closeCacheDialog(open: boolean) {
  if (!open) cacheToRemove.value = null;
}

function closeStagePicker(open: boolean) {
  if (!open) stagePicker.value = null;
}

function openPicker(build: LocalCommunityBuildDto, launchAll = false) {
  if (applyingStage.value) return;
  if (!launchAll) stagePicker.value = build;
  selectedStageIds.value = (build.stages ?? []).map(stage => stage.id);
  startStageId.value = build.lastStageId && selectedStageIds.value.includes(build.lastStageId)
    ? build.lastStageId : selectedStageIds.value[0] ?? '';
  if (launchAll) void importSelection(true, build);
}

async function importSelection(launch: boolean, build = stagePicker.value) {
  if (!build || !selectedStageIds.value.length || applyingStage.value) return;
  applyingStage.value = true;
  try {
    await hub.importStages(build.source, build.id, selectedStageIds.value, launch ? startStageId.value : undefined);
    stagePicker.value = null;
    selectedGroupKey.value = groupKey(build);
    hub.section = 'presets';
    if (launch) await router.push('/');
    else toast.success('所选阶段已加入方案库');
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  } finally {
    applyingStage.value = false;
  }
}
</script>

<template>
  <div class="flex h-full overflow-hidden">
    <!-- 左侧 240px 模板 B 导航目录（窄屏时收起为顶部横向栏） -->
    <aside class="flex w-[216px] shrink-0 flex-col justify-between overflow-y-auto border-r border-edge-subtle bg-surface-1 p-3 xl:w-[256px]">
      <div class="space-y-3">
        <div class="flex items-center justify-between gap-2">
          <div>
            <h1 class="font-display text-[16px] leading-[22px] font-bold text-ink-primary">
              BD 大厅
            </h1>
            <p class="mt-0.5 text-[11px] leading-[15px] text-ink-muted">
              构筑与阶段管理
            </p>
          </div>
          <AppBadge tone="gold" size="sm">
            {{ hub.hubData?.dataVersion ?? '—' }}
          </AppBadge>
        </div>

        <nav class="flex gap-1.5">
          <button
            v-for="item in sectionItems"
            :key="item.key"
            type="button"
            :class="[
              'flex flex-auto min-w-0 items-center justify-between gap-1 rounded-md border px-1 py-2 text-[13px] leading-[20px] font-medium transition-colors duration-120 cursor-pointer',
              hub.section === item.key
                ? 'border-edge-gold bg-brand-gold-soft text-ink-gold'
                : 'border-transparent bg-surface-2/60 text-ink-secondary hover:bg-surface-3 hover:text-ink-primary',
            ]"
            @click="hub.section = item.key"
          >
            <span class="truncate">{{ item.label }}</span>
            <span class="rounded-full bg-surface-3 px-1.5 py-0.5 text-[11px] leading-[15px] tabular-nums text-ink-muted">
              {{ item.count }}
            </span>
          </button>
        </nav>

        <div v-if="hub.section === 'presets'" class="space-y-1">
          <AppButton
            v-for="group in visibleGroups" :key="group.key" variant="ghost"
            :class="cn('h-auto min-h-12 w-full justify-start px-2 py-1.5 text-left', group.key === selectedGroup?.key && 'border-edge-gold/60 bg-brand-gold-soft')"
            :aria-pressed="group.key === selectedGroup?.key" @click="selectedGroupKey = group.key"
          >
            <span class="min-w-0 flex-1">
              <span class="block truncate font-semibold">{{ group.name }}</span>
              <span class="block truncate text-[11px] text-ink-secondary">{{ group.rows.length }} 个阶段 · {{ group.source }}</span>
            </span>
          </AppButton>
        </div>
        <AppButton v-else variant="secondary" size="sm" class="w-full justify-start" @click="hub.openCommunityBrowser()">
          <Globe class="h-4 w-4" />打开内置导入浏览器
        </AppButton>
      </div>

      <div class="mt-3 border-t border-edge-subtle pt-3">
        <div class="flex items-center justify-between text-[11px] leading-[15px] text-ink-muted">
          <span>赛季数据热更新</span>
          <span class="tabular-nums">{{ hub.hubData?.dataVersion ?? 'local' }}</span>
        </div>
        <AppButton
          variant="ghost"
          size="sm"
          class="mt-1.5 w-full justify-start"
          :loading="hub.syncing"
          @click="handleSyncRemote"
        >
          <RefreshCw class="h-3.5 w-3.5" />
          检查并同步赛季数据
        </AppButton>
      </div>
    </aside>

    <!-- 右侧内容工作区 -->
    <section class="min-h-0 min-w-0 flex-1 overflow-y-auto p-3 sm:p-4">
      <!-- 骨架加载态 -->
      <div v-if="hub.loading && !hub.hubData" class="grid grid-cols-1 gap-3 md:grid-cols-2">
        <AppSkeleton class="h-[148px]" />
        <AppSkeleton class="h-[148px]" />
        <AppSkeleton class="h-[148px]" />
        <AppSkeleton class="h-[148px]" />
      </div>

      <AppEmptyState v-else-if="hub.error" title="无法读取方案库" :description="hub.error" action-label="重试" @action="hub.loadAll()" />

      <!-- 方案库 -->
      <div v-else-if="hub.section === 'presets'" class="space-y-3">
        <div class="flex flex-wrap items-center justify-between gap-2">
          <div class="flex min-w-0 flex-1 items-center gap-2">
            <AppSearchInput
              ref="presetSearchRef"
              v-model="hub.presetQuery"
              placeholder="搜索本地方案名称、职业或来源..."
              class="w-full max-w-[340px]"
            />
          </div>

          <div class="flex flex-wrap gap-1.5">
            <AppButton variant="secondary" size="sm" @click="openImportShareModal"><KeyRound class="h-4 w-4" />分享码</AppButton>
            <AppButton variant="secondary" size="sm" @click="openCreateModal"><FolderPlus class="h-4 w-4" />新建</AppButton>
            <AppButton variant="primary" size="sm" @click="hub.section = 'import'"><Download class="h-4 w-4" />导入构筑</AppButton>
          </div>
        </div>

        <AppCard v-if="hub.activePresetName || hub.filterPaused" padding="sm" class="flex flex-wrap items-center gap-2">
          <AppBadge :tone="hub.filterPaused ? 'warning' : 'success'" size="sm">{{ hub.filterPaused ? '过滤已暂停' : '过滤已启用' }}</AppBadge>
          <span class="min-w-0 flex-1 truncate">{{ hub.activePresetName }}</span>
          <AppButton v-if="hub.activePresetName" variant="secondary" size="sm" @click="toggleFilter">
            {{ hub.filterPaused ? '恢复过滤' : '禁用过滤' }}
          </AppButton>
        </AppCard>

        <AppEmptyState
          v-if="!selectedGroup" title="没有匹配的构筑方案"
          description="从社区网站导入构筑，或粘贴 D4C1 分享码。"
          action-label="从社区网站导入" @action="hub.section = 'import'"
        />
        <AppCard v-else padding="sm" class="space-y-2">
          <header class="flex flex-wrap items-start gap-2 px-2 py-1">
            <div class="min-w-0 flex-1">
              <h2 class="break-words text-[18px] font-semibold">{{ selectedGroup.name }}</h2>
              <p class="text-[12px] text-ink-secondary">{{ selectedGroup.source }} · {{ selectedGroup.rows.length }} 个阶段 · {{ selectedGroup.rows[0].preset.className }}</p>
            </div>
            <AppButton v-if="selectedGroup.build" variant="ghost" size="sm" :loading="hub.refreshingBuild" @click="refreshCommunityBuild(selectedGroup.build)">
              <RefreshCw class="h-4 w-4" />立即同步
            </AppButton>
            <AppButton v-if="recentRow" size="sm" variant="secondary" :disabled="applyingStage" @click="openStage(recentRow, selectedGroup)">
              打开当前阶段
            </AppButton>
            <AppButton
              v-if="selectedGroup.rows.length > 1" variant="icon" size="sm" tooltip="删除整套构筑"
              @click="openDeleteModal(selectedGroup.name, selectedGroup.rows.map(row => row.preset.name))"
            >
              <Trash2 class="h-4 w-4 text-status-danger" />
            </AppButton>
          </header>
          <p v-if="selectedGroup.build?.sync" class="px-2 text-[12px] text-ink-secondary" role="status">
            {{ selectedGroup.build.sync.message }}
            <span v-if="selectedGroup.build.sync.checkedAt"> · {{ new Date(selectedGroup.build.sync.checkedAt).toLocaleString() }}</span>
          </p>
          <table class="w-full table-fixed text-left text-[12px]">
            <thead class="border-y border-edge-subtle text-ink-secondary">
              <tr>
                <th scope="col" class="px-2 py-2">阶段</th>
                <th scope="col" class="w-24">装备 / 词缀</th>
                <th scope="col" class="w-20">巅峰</th>
                <th scope="col" class="w-[184px]">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="(row, index) in selectedGroup.rows" :key="row.id" class="border-b border-edge-subtle" :class="{ 'bg-brand-gold-soft': row.preset.isActive }">
                <th scope="row" class="px-2 py-2 font-medium">
                  <span class="mr-1 text-ink-muted">{{ String(index + 1).padStart(2, '0') }}</span>
                  <span class="break-words">{{ row.label }}</span>
                </th>
                <td>{{ row.stage ? row.stage.gearCount + ' 件 · ' : '' }}{{ row.stage?.affixCount ?? row.preset.affixCount }} 条</td>
                <td>{{ row.stage?.paragonCount ?? row.preset.paragonBoardCount }} 盘 <span v-if="row.stage">{{ row.stage.paragonPoints }} 点</span></td>
                <td>
                  <div class="flex flex-wrap items-center">
                    <AppButton variant="secondary" size="sm" :disabled="applyingStage" @click="openStage(row, selectedGroup)">
                      <Swords class="h-4 w-4" />启动
                    </AppButton>
                    <AppButton variant="icon" size="sm" tooltip="编辑词缀" @click="openStage(row, selectedGroup, '/affixes')"><Filter class="h-4 w-4" /></AppButton>
                    <AppButton variant="icon" size="sm" tooltip="分享阶段" @click="openExportShareModal(row.preset.name)"><Share2 class="h-4 w-4" /></AppButton>
                    <AppButton variant="icon" size="sm" tooltip="重命名方案" @click="openRenameModal(row.preset.name)"><Pencil class="h-4 w-4" /></AppButton>
                    <AppButton variant="icon" size="sm" tooltip="删除阶段" @click="openDeleteModal(row.label, [row.preset.name])"><Trash2 class="h-4 w-4 text-status-danger" /></AppButton>
                  </div>
                </td>
              </tr>
            </tbody>
          </table>
        </AppCard>
      </div>

      <!-- 3. 外站抓取与导入 -->
      <div v-else class="space-y-4">
        <!-- 5 大支持站点入口 -->
        <div>
          <h2 class="mb-2 text-[13px] leading-[20px] font-semibold text-ink-secondary">
            社区网站
          </h2>
          <div class="grid grid-cols-1 gap-2 sm:grid-cols-2 xl:grid-cols-5">
            <AppCard
              v-for="portal in hub.hubData?.portals ?? []"
              :key="portal.source"
              variant="elevated"
              padding="sm"
              class="flex flex-col justify-between gap-2"
            >
              <div>
                <div class="flex items-center justify-between gap-1">
                  <div class="flex min-w-0 items-center gap-1.5">
                    <img
                      :src="getWebsiteIconUrl(portal.source)"
                      :alt="portal.name"
                      class="h-4 w-4 shrink-0 rounded-sm object-contain"
                    />
                    <span class="truncate text-[13px] leading-[20px] font-semibold text-ink-primary">{{ portal.name }}</span>
                  </div>
                  <AppButton
                    variant="icon"
                    size="sm"
                    :tooltip="`使用默认浏览器打开 ${portal.name}`"
                    @click="hub.openExternalUrl(portal.browseUrl)"
                  >
                    <ExternalLink class="h-3.5 w-3.5" />
                  </AppButton>
                </div>
                <p class="mt-1 line-clamp-2 text-[11px] leading-[15px] text-ink-muted">
                  {{ portal.hint }}
                </p>
              </div>
              <AppButton
                variant="secondary"
                size="sm"
                class="w-full"
                @click="hub.openCommunityBrowser(portal.browseUrl)"
              >
                <Globe class="h-3.5 w-3.5" />
                内置打开
              </AppButton>
            </AppCard>
          </div>
        </div>

        <AppCard variant="panel" padding="md" class="space-y-3">
          <div class="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
                导入构筑
              </h2>
              <p class="mt-0.5 text-[12px] leading-[18px] text-ink-secondary">
                粘贴配装详情页链接或暗黑核 ID。Maxroll 请使用 Planner 链接。
              </p>
            </div>
          </div>

          <div class="flex flex-wrap items-center gap-2">
            <AppInput
              :model-value="hub.importUrlInput"
              :disabled="hub.downloading"
              placeholder="粘贴配装链接（如 https://www.d2core.com/d4/planner?bd=25I3）或输入 25I3"
              class="flex-1"
              @update:model-value="handleUrlInputChange"
            />
            <AppButton
              variant="primary"
              size="md"
              :disabled="!hub.detectedUrl?.detected"
              :loading="hub.downloading"
              @click="handleDownloadByUrl(true)"
            >
              <Download class="h-4 w-4" />
              {{ hub.downloading ? '导入中…' : '导入全部并启动' }}
            </AppButton>
            <AppButton
              variant="secondary" :disabled="!hub.detectedUrl?.detected || hub.downloading"
              @click="handleDownloadByUrl(false)"
            >
              选择阶段导入
            </AppButton>
          </div>

          <p
            v-if="hub.importMessage"
            role="status"
            class="break-all text-[13px] leading-[20px]"
            :class="hub.downloading ? 'text-ink-secondary' : hub.importFailed ? 'text-status-danger' : 'text-status-success'"
          >
            {{ hub.importMessage }}
          </p>
          <div
            v-else-if="hub.importUrlInput.trim() && hub.detectedUrl"
            :class="[
              'flex items-center justify-between gap-2 rounded-md border px-3 py-2 text-[12px] leading-[18px]',
              hub.detectedUrl?.detected
                ? 'border-edge-gold bg-brand-gold-soft/30 text-ink-gold'
                : 'border-edge-subtle bg-surface-2 text-ink-muted',
            ]"
          >
            <span v-if="hub.detectedUrl?.detected">
              已识别来源：{{ hub.detectedUrl.sourceName }} · ID {{ hub.detectedUrl.displayId }}
            </span>
            <span v-else>
              请粘贴具体配装页链接。攻略目录和作者主页不能直接导入。
            </span>
          </div>
        </AppCard>

        <!-- 已下载本地原稿列表 -->
        <div class="space-y-2">
          <div class="flex flex-wrap items-center justify-between gap-2">
            <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
              已导入构筑 ({{ hub.hubData?.localBuilds.length ?? 0 }})
            </h2>
            <span class="text-[12px] leading-[18px] text-ink-muted">
              选取阶段后加入方案库。
            </span>
          </div>

          <AppEmptyState
            v-if="(hub.hubData?.localBuilds.length ?? 0) === 0"
            title="暂无已导入构筑"
            description="在上方粘贴配装链接抓取，或点击打开内置抓取浏览器直接一键抓取。"
          />

          <div v-else class="grid grid-cols-1 gap-2.5 lg:grid-cols-2">
            <AppCard
              v-for="item in hub.hubData?.localBuilds ?? []"
              :key="`${item.source}:${item.id}`"
              variant="elevated"
              padding="md"
              class="space-y-2.5"
            >
              <div class="flex items-start justify-between gap-2">
                <div class="min-w-0">
                  <div class="flex items-center gap-1.5">
                    <AppBadge tone="gold" size="sm">
                      <img
                        :src="getWebsiteIconUrl(item.sourceName || item.source)"
                        :alt="item.sourceName"
                        class="mr-1 h-3.5 w-3.5 shrink-0 object-contain"
                      />
                      {{ item.sourceName }}
                    </AppBadge>
                    <span class="text-[11px] leading-[15px] text-ink-muted tabular-nums">{{ item.id }}</span>
                    <span v-if="item.date" class="text-[11px] leading-[15px] text-ink-muted tabular-nums">· {{ item.date }}</span>
                  </div>
                  <h3 class="mt-1 truncate text-[14px] leading-[20px] font-semibold text-ink-primary" :title="item.name">
                    {{ item.name }}
                  </h3>
                </div>

                <AppButton
                  variant="icon"
                  size="sm"
                  tooltip="移除本地原稿缓存"
                  @click="cacheToRemove = item"
                >
                  <Trash2 class="h-3.5 w-3.5 text-ink-muted" />
                </AppButton>
              </div>

              <p v-if="item.sync" class="text-[12px] text-ink-secondary" role="status">{{ item.sync.message }}</p>
              <div class="flex flex-wrap gap-1.5 border-t border-edge-subtle pt-2">
                <AppButton v-if="item.stages?.length" variant="primary" size="sm" :disabled="applyingStage" @click="openPicker(item, true)">
                  <Swords class="h-4 w-4" />导入全部并启动
                </AppButton>
                <AppButton v-if="item.stages?.length" variant="secondary" size="sm" @click="openPicker(item)">
                  <Layers class="h-4 w-4" />选择阶段 · {{ item.stages.length }} 个
                </AppButton>
                <template v-else>
                  <AppButton
                    v-for="variant in item.variants"
                    :key="variant"
                    variant="secondary"
                    size="sm"
                    :disabled="applyingStage"
                    @click="handleCreateFromLocalVariant(item.source, item.id, variant)"
                  >
                    <Layers class="h-3.5 w-3.5 text-ink-gold" />
                    导入「{{ variant }}」
                  </AppButton>
                </template>
                <AppButton variant="ghost" size="sm" :disabled="hub.refreshingBuild || hub.downloading" @click="refreshCommunityBuild(item)">
                  <RefreshCw class="h-4 w-4" />立即同步
                </AppButton>
              </div>
            </AppCard>
          </div>
        </div>
      </div>
    </section>

    <!-- 分享码导入/导出模态框 -->
    <ShareCodeModal
      v-model:open="shareModalOpen"
      :mode="shareModalMode"
      :preset-name="sharePresetName"
      :initial-code="shareInitialCode"
      :loading="shareLoading"
      :error-message="shareError"
      @import-code="handleImportShareCode"
    />

    <!-- 新建方案模态框 -->
    <AppModal
      v-model:open="createModalOpen"
      size="sm"
      title="新建本地词缀方案"
      description="创建一个空白过滤方案，或从现有方案复制完整规则。"
      confirm-label="创建并启用"
      @confirm="confirmCreatePreset"
    >
      <div class="space-y-3">
        <div>
          <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">方案名称</label>
          <AppInput v-model="newPresetName" placeholder="例如：S16 圣骑士自定义" />
        </div>
        <div>
          <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">复制现有方案规则（可选）</label>
          <select
            v-model="copyFromPreset"
            class="h-[34px] w-full rounded-md border border-edge-strong bg-surface-2 px-2.5 text-[13px] leading-[20px] text-ink-primary focus:border-edge-gold focus:outline-none"
          >
            <option value="">空白方案（不含预设词缀）</option>
            <option v-for="p in hub.presets" :key="p.name" :value="p.name">{{ p.name }}</option>
          </select>
        </div>
      </div>
    </AppModal>

    <!-- 重命名模态框 -->
    <AppModal
      v-model:open="renameModalOpen"
      size="sm"
      title="重命名方案"
      confirm-label="保存名称"
      @confirm="confirmRenamePreset"
    >
      <div>
        <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">新名称</label>
        <AppInput v-model="renameNewName" />
      </div>
    </AppModal>

    <!-- 删除高危确认模态框（焦点默认在取消） -->
    <AppModal
      v-model:open="deleteModalOpen"
      size="sm"
      danger
      title="删除构筑方案"
      :description="`删除「${deleteTargetName}」的 ${deleteTargets.length} 个阶段及关联过滤规则。若包含当前阶段，拾取过滤将暂停。`"
      confirm-label="确认删除"
      @confirm="confirmDeletePreset"
    >
      <p class="text-[12px] leading-[18px] text-ink-secondary">
        如果你仍需保留配置备份，建议先取消并点击「导出 D4C1 分享码」留存单行备份。
      </p>
    </AppModal>
    <AppModal
      :open="Boolean(cacheToRemove)" title="移除构筑原稿" danger
      :description="`移除「${cacheToRemove?.name ?? ''}」的社区原稿缓存。依赖原稿的装备详情、技能和巅峰盘可能需要重新下载。`"
      confirm-label="移除原稿" @update:open="closeCacheDialog" @confirm="confirmRemoveCache"
    />

    <AppDrawer :open="Boolean(stagePicker)" :title="stagePicker?.name || '选择导入阶段'" width="480" @update:open="closeStagePicker">
      <div v-if="stagePicker" class="space-y-3">
        <div class="flex items-center justify-between gap-2">
          <h3 class="font-semibold">选择导入阶段</h3>
          <AppButton variant="ghost" size="sm" @click="selectedStageIds = selectedStageIds.length === stagePicker.stages?.length ? [] : (stagePicker.stages ?? []).map(stage => stage.id)">
            {{ selectedStageIds.length === stagePicker.stages?.length ? '取消全选' : '全选' }}
          </AppButton>
        </div>
        <label
          v-for="stage in stagePicker.stages" :key="stage.id"
          class="flex items-center gap-2 rounded-md border border-edge-subtle bg-surface-2 px-3 py-2"
        >
          <input v-model="selectedStageIds" type="checkbox" :value="stage.id" class="accent-edge-gold-bright" />
          <span class="min-w-0 flex-1">
            <span class="block break-words">{{ stage.name }}</span>
            <span class="text-[12px] text-ink-secondary">{{ stage.gearCount }} 件 · {{ stage.affixCount }} 词缀 · {{ stage.paragonCount }} 盘 · {{ stage.paragonPoints }} 点</span>
          </span>
          <span v-if="stage.presetName" class="shrink-0 text-[12px] text-status-success">已导入</span>
        </label>
        <div class="space-y-1">
          <p id="starting-stage-label" class="text-ink-secondary">起始阶段</p>
          <AppSelect v-model="startStageId" aria-labelledby="starting-stage-label" :options="startOptions" :disabled="!startOptions.length" placeholder="选择起始阶段" />
        </div>
        <div class="flex justify-end gap-2">
          <AppButton :disabled="!selectedStageIds.length || applyingStage" @click="importSelection(false)">仅导入</AppButton>
          <AppButton variant="primary" :disabled="!startStageId" :loading="applyingStage" @click="importSelection(true)">导入并启动</AppButton>
        </div>
      </div>
    </AppDrawer>
  </div>
</template>
