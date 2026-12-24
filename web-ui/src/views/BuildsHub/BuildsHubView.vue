<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import {
  Download,
  ExternalLink,
  FolderPlus,
  Globe,
  KeyRound,
  Layers,
  RefreshCw,
  Swords,
} from 'lucide-vue-next';
import {
  AppBadge,
  AppButton,
  AppDrawer,
  AppSelect,
  AppEmptyState,
  AppInput,
  AppModal,
  AppSearchInput,
  AppSkeleton,
} from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { buildLibrary, groupKey, preferredRow, type LibraryRow, type LibraryGroup } from '@/lib/buildLibrary';
import type { LocalCommunityBuildDto } from '@/api/types';
import { cn } from '@/lib/cn';
import { getWebsiteIconUrl } from '@/lib/staticAssets';
import { useHubStore } from '@/stores/hub';
import LibraryMenu from './LibraryMenu.vue';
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

const groups = computed(() => buildLibrary(hub.presets, hub.hubData?.localBuilds ?? []));
const activeGroup = computed(() => groups.value.find(group => group.rows.some(row => row.preset?.isActive)));
const visibleGroups = computed(() => {
  const query = hub.presetQuery.trim().toLowerCase();
  return groups.value.filter(group => [group.name, group.source,
    ...group.rows.flatMap(row => [row.label, row.preset?.name ?? '', row.preset?.className ?? '', row.preset?.sourceAuthor ?? '']),
  ].some(text => text.toLowerCase().includes(query)));
});
const selectedGroup = computed(() => visibleGroups.value.find(group => group.key === selectedGroupKey.value) ??
  visibleGroups.value.find(group => group.rows.some(row => row.preset?.isActive)) ?? visibleGroups.value[0]);
const recentRow = computed(() => selectedGroup.value && preferredRow(selectedGroup.value));
const savedNames = computed(() => selectedGroup.value?.rows.flatMap(row => row.preset ? [row.preset.name] : []) ?? []);
function viewGroup(key: string) {
  selectedGroupKey.value = key;
  hub.section = 'presets';
}

const isCurrent = computed(() => Boolean(activeGroup.value && activeGroup.value.key === selectedGroup.value?.key));
const importInput = ref<InstanceType<typeof AppInput>>();
const groupActions = computed(() => {
  const group = selectedGroup.value;
  const build = group?.build;
  const names = savedNames.value;
  const actions = [];
  if (build) actions.push({ label: '移除社区原稿', danger: true, run: () => { cacheToRemove.value = build; } });
  if (group && names.length > 1) actions.push({
    label: '删除全部已导入阶段', danger: true, run: () => openDeleteModal(group.name, names),
  });
  return actions;
});

function stageActions(row: LibraryRow, group: LibraryGroup) {
  const name = row.preset?.name;
  if (!name) return [];
  return [
    { label: '编辑词缀', run: () => openStage(row, group, '/affixes') },
    { label: '分享阶段', run: () => openExportShareModal(name) },
    { label: '重命名方案', run: () => openRenameModal(name) },
    { label: '删除阶段', danger: true, run: () => openDeleteModal(row.label, [name]) },
  ];
}

function closeImport(open: boolean) {
  if (!open && !hub.downloading) hub.section = 'presets';
}

watch(() => hub.section, section => {
  if (section === 'import') importInput.value?.focus();
}, { flush: 'post' });

const startOptions = computed(() => (stagePicker.value?.stages ?? [])
  .filter(stage => selectedStageIds.value.includes(stage.id))
  .map(stage => ({ value: stage.id, label: stage.name })));
watch(startOptions, options => {
  if (!options.some(option => option.value === startStageId.value)) startStageId.value = options[0]?.value ?? '';
});

let detectTimer: ReturnType<typeof setTimeout> | null = null;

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
  hub.section = 'presets';
});

async function openStage(row: LibraryRow, group: LibraryGroup, destination = '/') {
  if (applyingStage.value) return;
  applyingStage.value = true;
  try {
    if (group.build && row.stage && destination === '/') {
      const ids = group.rows.some(entry => entry.preset) ? [row.id] : group.rows.map(entry => entry.id);
      await hub.importStages(group.build.source, group.build.id, ids, row.id);
    } else if (row.preset) {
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
      hub.presetQuery = '';
      hub.section = 'presets';
      await router.push('/');
      toast.success(`已启用「${res.activePresetName}」`);
      return;
    }
    const downloaded = hub.hubData?.localBuilds.find(build =>
      build.source === res.source && (build.id.toLowerCase() === res.displayId.toLowerCase() ||
        build.url?.replace(/\/$/, '') === res.importTarget.replace(/\/$/, '')));
    if (downloaded?.stages?.length) {
      hub.presetQuery = '';
      viewGroup(groupKey(downloaded));
      openPicker(downloaded);
    }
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

function openPicker(build: LocalCommunityBuildDto) {
  if (applyingStage.value) return;
  stagePicker.value = build;
  selectedStageIds.value = (build.stages ?? []).map(stage => stage.id);
  startStageId.value = build.lastStageId && selectedStageIds.value.includes(build.lastStageId)
    ? build.lastStageId : selectedStageIds.value[0] ?? '';
}

async function importSelection(launch: boolean) {
  const build = stagePicker.value;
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
  <div class="flex h-full min-h-0 flex-col overflow-hidden" :inert="hub.section === 'import' || !!stagePicker">
    <header class="flex shrink-0 items-center gap-2 border-b border-edge-subtle bg-surface-1 px-4 py-3">
      <h1 class="mr-auto font-display text-[18px] font-semibold">BD 大厅</h1>
      <AppButton variant="ghost" @click="openImportShareModal"><KeyRound class="h-4 w-4" />导入分享码</AppButton>
      <AppButton variant="secondary" @click="openCreateModal"><FolderPlus class="h-4 w-4" />新建方案</AppButton>
      <AppButton variant="primary" @click="hub.section = 'import'">
        <Download class="h-4 w-4" />导入构筑
      </AppButton>
    </header>
    <div class="flex min-h-0 flex-1">
      <aside class="flex w-[240px] shrink-0 flex-col border-r border-edge-subtle bg-surface-1 xl:w-[268px]">
        <div class="space-y-3 p-3">
          <h2 class="flex items-center justify-between text-[14px] font-semibold">
            我的方案库
            <span class="text-[12px] font-normal tabular-nums text-ink-secondary">{{ visibleGroups.length }} 套</span>
          </h2>
          <AppSearchInput ref="presetSearchRef" v-model="hub.presetQuery" placeholder="搜索构筑、作者、职业" />
        </div>
        <div class="min-h-0 flex-1 space-y-1 overflow-y-auto px-2 pb-2 [scrollbar-gutter:stable]">
          <AppButton
            v-for="group in visibleGroups" :key="group.key" variant="ghost"
            :class="cn('h-auto min-h-14 w-full justify-start gap-2 px-2 py-2 text-left', group.key === selectedGroup?.key && 'border-edge-gold bg-brand-gold-soft text-ink-primary')"
            :aria-pressed="group.key === selectedGroup?.key" :title="group.name" @click="viewGroup(group.key)"
          >
            <img v-if="group.build" :src="getWebsiteIconUrl(group.source)" alt="" class="h-5 w-5 shrink-0 object-contain" />
            <FolderPlus v-else class="h-5 w-5 shrink-0 text-ink-muted" />
            <span class="min-w-0 flex-1">
              <span class="block truncate text-[13px] font-semibold">{{ group.name }}</span>
              <span class="mt-1 flex items-center gap-2 text-[11px] text-ink-secondary">
                <span class="truncate">{{ group.source }} · {{ group.rows.length }} 阶段</span>
                <span v-if="group.key === activeGroup?.key" class="ml-auto shrink-0 text-ink-gold">当前目标</span>
              </span>
            </span>
          </AppButton>
        </div>
        <div class="flex items-center justify-between border-t border-edge-subtle p-2">
          <span class="pl-1 text-[11px] text-ink-muted">{{ hub.hubData?.dataVersion }}</span>
          <AppButton variant="ghost" size="sm" :loading="hub.syncing" @click="handleSyncRemote">
            <RefreshCw class="h-3.5 w-3.5" />同步赛季数据
          </AppButton>
        </div>
      </aside>
      <section class="min-h-0 min-w-0 flex-1 overflow-y-auto p-4 xl:p-6">
        <AppSkeleton v-if="hub.loading && !hub.hubData" class="h-[148px]" />
        <AppEmptyState v-else-if="hub.error" title="无法读取方案库" :description="hub.error" action-label="重试" @action="hub.loadAll()" />
        <AppEmptyState
          v-else-if="!selectedGroup" :title="hub.presetQuery ? '没有匹配的构筑' : '方案库为空'"
          :description="hub.presetQuery ? '试试其他构筑名称、作者或职业。' : '粘贴配装链接、暗黑核 ID 或分享码来添加构筑。'"
          :action-label="hub.presetQuery ? '清空搜索' : '导入构筑'"
          @action="hub.presetQuery ? presetSearchRef?.clear() : hub.section = 'import'"
        />
        <div v-else class="space-y-5">
          <header class="space-y-2">
            <div class="flex items-center gap-2 text-[12px] text-ink-secondary">
              <AppBadge :tone="isCurrent ? 'gold' : 'neutral'" size="sm">{{ isCurrent ? '当前目标' : '预览' }}</AppBadge>
              <span>{{ selectedGroup.source }}</span>
              <span v-if="recentRow?.preset">· {{ recentRow.preset.className }}</span>
              <span v-if="selectedGroup.build?.sync" class="ml-auto truncate" role="status" :title="selectedGroup.build.sync.message">
                {{ selectedGroup.build.sync.message }}
                <span v-if="selectedGroup.build.sync.checkedAt">{{ new Date(selectedGroup.build.sync.checkedAt).toLocaleTimeString() }}</span>
              </span>
            </div>
            <h2 class="break-words text-[20px] font-semibold leading-7 text-ink-primary">{{ selectedGroup.name }}</h2>
            <div class="flex flex-wrap items-center gap-2">
              <AppButton v-if="recentRow" variant="primary" :disabled="applyingStage" @click="openStage(recentRow, selectedGroup)">
                <Swords class="h-4 w-4" />{{ isCurrent ? (hub.filterPaused ? '恢复并打开' : '打开目标构筑') : '设为目标并启动' }}
              </AppButton>
              <AppButton v-if="isCurrent" variant="secondary" @click="toggleFilter">
                {{ hub.filterPaused ? '恢复过滤' : '禁用过滤' }}
              </AppButton>
              <AppButton v-if="selectedGroup.build" variant="ghost" :loading="hub.refreshingBuild" @click="refreshCommunityBuild(selectedGroup.build)">
                <RefreshCw class="h-4 w-4" />立即同步
              </AppButton>
              <LibraryMenu v-if="groupActions.length" label="更多构筑操作" :actions="groupActions" />
            </div>
          </header>

          <div>
            <div class="mb-2 flex min-h-8 items-center gap-3">
              <h3 class="text-[14px] font-semibold">构筑阶段</h3>
              <span v-if="selectedGroup.build" class="text-[12px] text-ink-secondary">
                {{ savedNames.length ? `已导入 ${savedNames.length} / ${selectedGroup.rows.length}` : '首次启动会导入全部阶段' }}
              </span>
              <AppButton v-if="selectedGroup.build" variant="secondary" size="sm" class="ml-auto" @click="openPicker(selectedGroup.build)">
                <Layers class="h-4 w-4" />选择阶段导入
              </AppButton>
            </div>
            <div class="overflow-hidden rounded-md border border-edge-subtle">
              <table class="w-full table-fixed text-left text-[12px] tabular-nums">
                <thead class="bg-surface-2 text-ink-secondary">
                  <tr>
                    <th scope="col" class="px-3 py-2 font-medium">阶段名称</th>
                    <th scope="col" class="w-24 font-medium xl:w-32">装备 / 词缀</th>
                    <th scope="col" class="w-24 font-medium xl:w-32">巅峰盘 / 点数</th>
                    <th scope="col" class="w-28 pr-3 text-right font-medium">操作</th>
                  </tr>
                </thead>
                <tbody>
                  <tr
                    v-for="row in selectedGroup.rows" :key="row.id"
                    class="border-t border-edge-subtle hover:bg-surface-3"
                    :class="row.preset?.isActive ? 'bg-brand-gold-soft' : 'bg-surface-1'"
                  >
                    <th scope="row" class="break-words px-3 py-2 text-[13px] font-medium">
                      <span :class="{ 'text-ink-gold': row.preset?.isActive }">{{ row.label }}</span>
                      <span v-if="row.preset?.isActive" class="ml-2 text-[11px] text-ink-gold">{{ hub.filterPaused ? '已暂停' : '生效中' }}</span>
                      <span v-else-if="!row.preset" class="ml-2 text-[11px] text-ink-muted">未导入</span>
                    </th>
                    <td class="text-ink-secondary">{{ row.stage ? row.stage.gearCount + ' 件 / ' : '' }}{{ row.stage?.affixCount ?? row.preset?.affixCount }} 条</td>
                    <td class="text-ink-secondary">{{ row.stage?.paragonCount ?? row.preset?.paragonBoardCount }} 盘<span v-if="row.stage"> / {{ row.stage.paragonPoints }} 点</span></td>
                    <td>
                      <div class="flex min-h-10 items-center justify-end gap-1 pr-2">
                        <AppButton variant="secondary" size="sm" :disabled="applyingStage" @click="openStage(row, selectedGroup)">
                          {{ row.preset?.isActive && !hub.filterPaused ? '打开' : row.preset ? '启动' : '导入并启动' }}
                        </AppButton>
                        <LibraryMenu v-if="row.preset" :label="`${row.label} 更多操作`" :actions="stageActions(row, selectedGroup)" />
                      </div>
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
          </div>
        </div>
      </section>
    </div>

    <AppDrawer :open="hub.section === 'import'" title="导入构筑" width="480" @update:open="closeImport">
      <div class="space-y-5">
        <div class="space-y-2">
          <label for="community-url" class="text-[13px] font-semibold">配装链接或暗黑核 ID</label>
          <AppInput
            id="community-url" ref="importInput" :model-value="hub.importUrlInput" :disabled="hub.downloading"
            placeholder="粘贴配装详情页链接，或输入 25I3"
            @update:model-value="handleUrlInputChange"
          />
          <p v-if="hub.importMessage" role="status" class="break-all text-[12px]" :class="hub.importFailed ? 'text-status-danger' : 'text-ink-secondary'">
            {{ hub.importMessage }}
          </p>
          <p v-else-if="hub.detectedUrl?.detected" class="text-[12px] text-ink-gold">已识别 {{ hub.detectedUrl.sourceName }} · ID {{ hub.detectedUrl.displayId }}</p>
          <p v-else class="text-[12px] text-ink-muted">{{ hub.detectedUrl ? '无法识别，请检查配装详情页链接。' : '首次导入默认启动第一阶段，再次导入恢复上次阶段。' }}</p>
        </div>
        <div class="border-t border-edge-subtle pt-4">
          <div class="mb-2 flex items-center justify-between">
            <h3 class="text-[13px] font-semibold">社区网站</h3>
            <AppButton variant="ghost" size="sm" @click="hub.openCommunityBrowser()"><Globe class="h-4 w-4" />内置浏览器</AppButton>
          </div>
          <div v-for="portal in hub.hubData?.portals ?? []" :key="portal.source" class="flex items-center gap-2 border-b border-edge-subtle py-1">
            <AppButton variant="ghost" class="min-w-0 flex-1 justify-start" :title="portal.hint" @click="hub.openCommunityBrowser(portal.browseUrl)">
              <img :src="getWebsiteIconUrl(portal.source)" alt="" class="h-4 w-4 object-contain" />
              {{ portal.name }}
            </AppButton>
            <AppButton variant="icon" :tooltip="`使用默认浏览器打开 ${portal.name}`" @click="hub.openExternalUrl(portal.browseUrl)">
              <ExternalLink class="h-4 w-4" />
            </AppButton>
          </div>
        </div>
      </div>
      <template #footer>
        <div class="flex justify-end gap-2">
          <AppButton variant="ghost" :disabled="hub.downloading" @click="closeImport(false)">取消</AppButton>
          <AppButton variant="secondary" :disabled="!hub.detectedUrl?.detected || hub.downloading" @click="handleDownloadByUrl(false)">选择阶段导入</AppButton>
          <AppButton variant="primary" :disabled="!hub.detectedUrl?.detected" :loading="hub.downloading" @click="handleDownloadByUrl(true)">
            {{ hub.downloading ? '导入中…' : '导入全部并启动' }}
          </AppButton>
        </div>
      </template>
    </AppDrawer>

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
        {{ selectedGroup?.build ? '社区原稿会保留在方案库，之后可重新导入。' : '可在删除前通过分享码备份配置。' }}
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
