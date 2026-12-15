<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue';
import { useRouter } from 'vue-router';
import {
  CheckCircle2,
  Compass,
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
  Sparkles,
  Swords,
  Trash2,
} from 'lucide-vue-next';
import {
  AppBadge,
  AppButton,
  AppCard,
  AppEmptyState,
  AppInput,
  AppModal,
  AppSearchInput,
  AppSkeleton,
} from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { CLASS_META } from '@/lib/ruleColors';
import { getClassIconUrl, getStaticIconUrl, getWebsiteIconUrl } from '@/lib/staticAssets';
import { useHubStore, type HubSection } from '@/stores/hub';
import ShareCodeModal from './ShareCodeModal.vue';

const router = useRouter();
const toast = useToast();
const hub = useHubStore();

const presetSearchRef = ref<InstanceType<typeof AppSearchInput> | null>(null);
const curatedSearchRef = ref<InstanceType<typeof AppSearchInput> | null>(null);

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
const deleteTargetName = ref('');

let detectTimer: ReturnType<typeof setTimeout> | null = null;

const sectionItems = computed<{ key: HubSection; label: string; count: number }[]>(() => [
  { key: 'presets', label: '我的方案库', count: hub.presets.length },
  { key: 'curated', label: '精选赛季推荐', count: hub.hubData?.curatedBuilds.length ?? 0 },
  { key: 'import', label: '外站抓取与导入', count: hub.hubData?.localBuilds.length ?? 0 },
]);

const playstyles = [
  { value: '', label: '全部玩法' },
  { value: '速刷', label: '速刷' },
  { value: '冲层', label: '冲层' },
  { value: '刷首领', label: '刷首领' },
  { value: '开荒', label: '开荒' },
];

function handleGlobalKeyDown(e: KeyboardEvent) {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'f') {
    if (hub.section === 'presets') {
      e.preventDefault();
      presetSearchRef.value?.focus();
    } else if (hub.section === 'curated') {
      e.preventDefault();
      curatedSearchRef.value?.focus();
    }
  }
}

onMounted(() => {
  hub.initEventListeners((source) => {
    toast.success(`已完成 ${source} 构筑抓取并更新本地库`);
  });
  void hub.loadAll();
  window.addEventListener('keydown', handleGlobalKeyDown);
});

onBeforeUnmount(() => {
  if (detectTimer) clearTimeout(detectTimer);
  window.removeEventListener('keydown', handleGlobalKeyDown);
  hub.disposeEventListeners();
});

async function handleActivate(name: string) {
  try {
    await hub.activatePreset(name);
    toast.success(`已启用并同步过滤方案「${name}」`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleOpenInStudio(name: string) {
  await handleActivate(name);
  await router.push('/');
}

async function handleOpenInWorkbench(name: string) {
  await handleActivate(name);
  await router.push('/affixes');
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

function openDeleteModal(name: string) {
  deleteTargetName.value = name;
  deleteModalOpen.value = true;
}

async function confirmDeletePreset() {
  const target = deleteTargetName.value;
  try {
    await hub.deletePreset(target);
    deleteModalOpen.value = false;
    toast.info(`已删除方案「${target}」`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleImportCurated(buildId: string) {
  try {
    const presetName = await hub.importCuratedBuild(buildId);
    toast.success(`已导入精选构筑并激活「${presetName}」`);
    hub.section = 'presets';
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

function handleUrlInputChange(val: string) {
  hub.importUrlInput = val;
  if (detectTimer) clearTimeout(detectTimer);
  detectTimer = setTimeout(() => {
    void hub.detectUrl(val);
  }, 150);
}

async function handleDownloadByUrl() {
  try {
    const res = await hub.startDownload();
    toast.info(`正在后台抓取 ${res.sourceName} (${res.displayId})...`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleCreateFromLocalVariant(source: string, buildId: string, variantName: string) {
  try {
    const presetName = await hub.createPresetFromLocalBuild(source, buildId, variantName);
    toast.success(`已生成并启用过滤方案「${presetName}」`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

async function handleSyncRemote() {
  const msg = await hub.syncRemoteData();
  toast.info(msg);
}

function getTierTone(tier: string): 'gold' | 'warning' | 'info' {
  const upper = tier.toUpperCase();
  if (upper === 'S+') return 'gold';
  if (upper === 'S') return 'warning';
  return 'info';
}

function splitPresetTitle(name: string): { parentTitle: string; variantTitle: string } {
  const sep = name.lastIndexOf(' - ');
  if (sep > 0 && sep + 3 < name.length) {
    return {
      parentTitle: name.slice(0, sep).trim(),
      variantTitle: name.slice(sep + 3).trim(),
    };
  }
  const midDot = name.lastIndexOf(' · ');
  if (midDot > 0 && midDot + 3 < name.length) {
    return {
      parentTitle: name.slice(0, midDot).trim(),
      variantTitle: name.slice(midDot + 3).trim(),
    };
  }
  return {
    parentTitle: '',
    variantTitle: name,
  };
}
</script>

<template>
  <div class="flex h-full flex-col overflow-hidden lg:flex-row">
    <!-- 左侧 240px 模板 B 导航目录（窄屏时收起为顶部横向栏） -->
    <aside class="shrink-0 border-b border-edge-subtle bg-surface-1 p-3 lg:w-[240px] lg:border-r lg:border-b-0 lg:flex lg:flex-col lg:justify-between">
      <div class="space-y-3">
        <div class="flex items-center justify-between gap-2">
          <div>
            <h1 class="font-display text-[16px] leading-[22px] font-bold text-ink-primary">
              BD 大厅
            </h1>
            <p class="mt-0.5 text-[11px] leading-[15px] text-ink-muted">
              方案管理 · 赛季精选 · 分享码
            </p>
          </div>
          <AppBadge tone="gold" size="sm">
            {{ hub.hubData?.dataVersion ?? 's16' }}
          </AppBadge>
        </div>

        <nav class="flex gap-1.5 overflow-x-auto lg:flex-col lg:overflow-visible">
          <button
            v-for="item in sectionItems"
            :key="item.key"
            type="button"
            :class="[
              'flex shrink-0 items-center justify-between gap-2 rounded-md border px-2.5 py-2 text-[13px] leading-[20px] font-medium transition-colors duration-120 cursor-pointer',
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

        <div class="hidden border-t border-edge-subtle pt-3 lg:block">
          <p class="mb-2 text-[11px] leading-[15px] font-semibold text-ink-muted">
            快捷工具
          </p>
          <div class="space-y-1.5">
            <AppButton variant="secondary" size="sm" class="w-full justify-start" @click="openImportShareModal">
              <KeyRound class="h-3.5 w-3.5 text-ink-gold" />
              导入 D4C1 分享码
            </AppButton>
            <AppButton variant="secondary" size="sm" class="w-full justify-start" @click="openCreateModal">
              <FolderPlus class="h-3.5 w-3.5" />
              新建本地空方案
            </AppButton>
            <AppButton variant="secondary" size="sm" class="w-full justify-start" @click="hub.openCommunityBrowser()">
              <Globe class="h-3.5 w-3.5" />
              打开内置抓取浏览器
            </AppButton>
          </div>
        </div>
      </div>

      <div class="hidden border-t border-edge-subtle pt-3 lg:block">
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

      <!-- 1. 我的方案库 -->
      <div v-else-if="hub.section === 'presets'" class="space-y-3">
        <div class="flex flex-wrap items-center justify-between gap-2">
          <div class="flex min-w-0 flex-1 items-center gap-2">
            <AppSearchInput
              ref="presetSearchRef"
              v-model="hub.presetQuery"
              placeholder="搜索本地方案名称、职业或来源..."
              class="w-full max-w-[340px]"
            />
            <AppBadge tone="neutral" size="sm" class="hidden max-w-[260px] truncate xl:inline-flex">
              <span class="truncate">当前激活：{{ hub.activePresetName || '未选择' }}</span>
            </AppBadge>
          </div>

          <div class="flex flex-wrap items-center gap-1.5">
            <AppButton variant="secondary" size="sm" @click="openImportShareModal">
              <KeyRound class="h-3.5 w-3.5 text-ink-gold" />
              导入分享码
            </AppButton>
            <AppButton variant="primary" size="sm" @click="openCreateModal">
              <FolderPlus class="h-3.5 w-3.5" />
              新建方案
            </AppButton>
          </div>
        </div>

        <AppEmptyState
          v-if="hub.filteredPresets.length === 0"
          title="没有匹配的构筑方案"
          description="你可以从赛季精选推荐一键导入，或者粘贴朋友发来的 D4C1 分享码。"
          action-label="去精选推荐看看"
          @action="hub.section = 'curated'"
        />

        <div v-else class="grid grid-cols-1 gap-3 md:grid-cols-2 xl:grid-cols-3">
          <AppCard
            v-for="preset in hub.filteredPresets"
            :key="preset.name"
            variant="elevated"
            padding="md"
            :class="[
              'flex flex-col justify-between gap-3 transition-colors duration-120',
              preset.isActive && 'border-edge-gold bg-brand-gold-soft/20',
            ]"
          >
            <div class="space-y-2">
              <div class="flex items-start justify-between gap-2">
                <div class="min-w-0 flex-1">
                  <p
                    v-if="splitPresetTitle(preset.name).parentTitle"
                    class="truncate text-[11px] leading-[15px] text-ink-muted"
                    :title="preset.name"
                  >
                    {{ splitPresetTitle(preset.name).parentTitle }}
                  </p>
                  <div class="mt-0.5 flex items-center gap-1.5">
                    <img
                      :src="getClassIconUrl(preset.classShortCode || preset.classKey)"
                      :alt="preset.className"
                      class="h-5 w-5 shrink-0 object-contain"
                    />
                    <h2
                      :class="[
                        'truncate text-[15px] leading-[21px] font-bold',
                        preset.isActive ? 'text-ink-gold' : 'text-ink-primary',
                      ]"
                      :title="preset.name"
                    >
                      {{ splitPresetTitle(preset.name).variantTitle }}
                    </h2>
                  </div>
                  <div class="mt-1.5 flex flex-wrap items-center gap-1.5">
                    <AppBadge :tone="preset.isActive ? 'gold' : 'neutral'" size="sm">
                      {{ preset.isActive ? '当前启用' : preset.className }}
                    </AppBadge>
                    <AppBadge v-if="preset.sourceSite" tone="info" size="sm">
                      <img
                        :src="getWebsiteIconUrl(preset.sourceSite)"
                        :alt="preset.sourceSite"
                        class="mr-1 h-3.5 w-3.5 shrink-0 object-contain"
                      />
                      {{ preset.sourceSite }}
                    </AppBadge>
                  </div>
                </div>

                <div class="flex shrink-0 items-center gap-1">
                  <AppButton
                    variant="icon"
                    size="sm"
                    tooltip="导出 D4C1 分享码"
                    @click="openExportShareModal(preset.name)"
                  >
                    <Share2 class="h-3.5 w-3.5" />
                  </AppButton>
                  <AppButton
                    variant="icon"
                    size="sm"
                    tooltip="重命名方案"
                    @click="openRenameModal(preset.name)"
                  >
                    <Pencil class="h-3.5 w-3.5" />
                  </AppButton>
                  <AppButton
                    variant="icon"
                    size="sm"
                    tooltip="删除方案"
                    @click="openDeleteModal(preset.name)"
                  >
                    <Trash2 class="h-3.5 w-3.5 text-status-danger" />
                  </AppButton>
                </div>
              </div>

              <div class="flex flex-wrap items-center gap-x-3 gap-y-1 border-t border-edge-subtle pt-2 text-[12px] leading-[18px] text-ink-secondary tabular-nums">
                <span>词缀 {{ preset.affixCount }}</span>
                <span>威能 {{ preset.aspectCount }}</span>
                <span>暗金 {{ preset.uniqueCount }}</span>
                <span>符文 {{ preset.runeCount }}</span>
                <span v-if="preset.paragonBoardCount > 0">巅峰盘 {{ preset.paragonBoardCount }}</span>
              </div>
            </div>

            <div class="flex flex-wrap items-center justify-between gap-1.5 border-t border-edge-subtle pt-2">
              <AppButton
                :variant="preset.isActive ? 'secondary' : 'primary'"
                size="sm"
                :disabled="preset.isActive"
                @click="handleActivate(preset.name)"
              >
                <CheckCircle2 class="h-3.5 w-3.5" />
                {{ preset.isActive ? '已同步浮层' : '启用并同步' }}
              </AppButton>

              <div class="flex items-center gap-1.5">
                <AppButton variant="ghost" size="sm" @click="handleOpenInStudio(preset.name)">
                  <Swords class="h-3.5 w-3.5" />
                  构筑
                </AppButton>
                <AppButton variant="ghost" size="sm" @click="handleOpenInWorkbench(preset.name)">
                  <Filter class="h-3.5 w-3.5" />
                  词缀
                </AppButton>
              </div>
            </div>
          </AppCard>
        </div>
      </div>

      <!-- 2. 精选赛季推荐 -->
      <div v-else-if="hub.section === 'curated'" class="space-y-3">
        <div class="flex flex-wrap items-center justify-between gap-2">
          <AppSearchInput
            ref="curatedSearchRef"
            v-model="hub.curatedQuery"
            placeholder="搜索流派、核心暗金、掉落首领或威能..."
            class="w-full max-w-[360px]"
          />
          <AppBadge tone="neutral" size="sm">
            筛选结果 {{ hub.filteredCuratedBuilds.length }} 套
          </AppBadge>
        </div>

        <!-- 职业 & 玩法筛选条 -->
        <div class="flex flex-wrap items-center gap-1.5">
          <button
            type="button"
            :class="[
              'rounded-sm border px-2 py-1 text-[12px] leading-[18px] transition-colors duration-120 cursor-pointer',
              hub.curatedClassFilter === ''
                ? 'border-edge-gold bg-brand-gold-soft text-ink-gold'
                : 'border-edge-subtle bg-surface-2 text-ink-secondary hover:text-ink-primary',
            ]"
            @click="hub.curatedClassFilter = ''"
          >
            全职业
          </button>
          <button
            v-for="cls in CLASS_META"
            :key="cls.key"
            type="button"
            :class="[
              'inline-flex items-center gap-1.5 rounded-sm border px-2 py-1 text-[12px] leading-[18px] transition-colors duration-120 cursor-pointer',
              hub.curatedClassFilter === cls.key
                ? cls.activeChipClass
                : 'border-edge-subtle bg-surface-2 text-ink-secondary hover:text-ink-primary',
            ]"
            @click="hub.curatedClassFilter = hub.curatedClassFilter === cls.key ? '' : cls.key"
          >
            <img :src="getClassIconUrl(cls.key)" :alt="cls.name" class="h-4 w-4 shrink-0 object-contain" />
            <span>{{ cls.name }}</span>
          </button>
        </div>

        <div class="flex flex-wrap items-center gap-1.5">
          <button
            v-for="style in playstyles"
            :key="style.value"
            type="button"
            :class="[
              'rounded-sm border px-2 py-0.5 text-[11px] leading-[15px] transition-colors duration-120 cursor-pointer',
              hub.curatedPlaystyleFilter === style.value
                ? 'border-edge-gold bg-brand-gold-soft text-ink-gold'
                : 'border-edge-subtle bg-surface-1 text-ink-muted hover:text-ink-primary',
            ]"
            @click="hub.curatedPlaystyleFilter = style.value"
          >
            {{ style.label }}
          </button>
        </div>

        <AppEmptyState
          v-if="hub.filteredCuratedBuilds.length === 0"
          title="没有匹配的精选流派"
          description="请尝试清空搜索词或切换其他职业与玩法标签。"
          action-label="重置筛选"
          @action="hub.curatedQuery = ''; hub.curatedClassFilter = ''; hub.curatedPlaystyleFilter = ''"
        />

        <div v-else class="grid grid-cols-1 gap-3 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.05fr)] items-start">
          <!-- 精选列表 -->
          <div class="space-y-2">
            <AppCard
              v-for="build in hub.filteredCuratedBuilds"
              :key="build.id"
              variant="interactive"
              padding="sm"
              :class="[
                'space-y-1.5',
                hub.selectedCuratedBuild?.id === build.id && 'border-edge-gold bg-brand-gold-soft/20',
              ]"
              @click="hub.selectedCuratedId = build.id"
            >
              <div class="flex items-start justify-between gap-2">
                <div class="flex min-w-0 items-center gap-2">
                  <img
                    :src="getClassIconUrl(build.classId)"
                    :alt="build.className"
                    class="h-5 w-5 shrink-0 object-contain"
                  />
                  <h3 class="truncate text-[14px] leading-[20px] font-semibold text-ink-primary">
                    {{ build.title }}
                  </h3>
                </div>
                <AppBadge :tone="getTierTone(build.tier)" size="sm">
                  {{ build.tier }}
                </AppBadge>
              </div>
              <p class="line-clamp-2 text-[12px] leading-[18px] text-ink-secondary">
                {{ build.summary }}
              </p>
              <div class="flex flex-wrap items-center gap-1.5">
                <AppBadge tone="neutral" size="sm">{{ build.className }}</AppBadge>
                <AppBadge tone="info" size="sm">{{ build.sourceName }}</AppBadge>
                <span
                  v-for="tag in build.playstyleTags"
                  :key="tag"
                  class="rounded-sm bg-surface-3 px-1.5 py-0.5 text-[11px] leading-[15px] text-ink-muted"
                >
                  {{ tag }}
                </span>
              </div>
            </AppCard>
          </div>

          <!-- 精选流派档案详情 -->
          <AppCard
            v-if="hub.selectedCuratedBuild"
            variant="panel"
            padding="md"
            class="space-y-4 lg:sticky lg:top-0"
          >
            <div class="flex items-start justify-between gap-2 border-b border-edge-subtle pb-3">
              <div class="min-w-0">
                <div class="flex items-center gap-2">
                  <AppBadge :tone="getTierTone(hub.selectedCuratedBuild.tier)" size="sm">
                    {{ hub.selectedCuratedBuild.tier }} 梯度
                  </AppBadge>
                  <span class="text-[12px] leading-[18px] text-ink-secondary">
                    {{ hub.selectedCuratedBuild.className }} · {{ hub.selectedCuratedBuild.sourceName }}
                  </span>
                </div>
                <h2 class="mt-1.5 text-[16px] leading-[22px] font-bold text-ink-gold">
                  {{ hub.selectedCuratedBuild.title }}
                </h2>
              </div>
            </div>

            <p class="text-[13px] leading-[20px] text-ink-secondary">
              {{ hub.selectedCuratedBuild.summary }}
            </p>

            <div>
              <h3 class="mb-2 text-[12px] leading-[18px] font-semibold text-ink-bronze">
                核心暗金与定点首领出处 ({{ hub.selectedCuratedBuild.uniques.length }})
              </h3>
              <div class="space-y-1.5">
                <div
                  v-for="u in hub.selectedCuratedBuild.uniques"
                  :key="u.id"
                  class="flex items-center justify-between gap-2 border-b border-edge-subtle/60 pb-1.5 text-[13px] leading-[20px]"
                >
                  <span class="flex items-center gap-1.5 font-medium text-rarity-unique">
                    <img :src="getStaticIconUrl('unique_icon.png')" alt="暗金" class="h-4 w-4 shrink-0 object-contain" />
                    {{ u.name }}
                  </span>
                  <AppBadge tone="neutral" size="sm">{{ u.source }}</AppBadge>
                </div>
              </div>
            </div>

            <div>
              <h3 class="mb-2 text-[12px] leading-[18px] font-semibold text-ink-bronze">
                核心威能配置 ({{ hub.selectedCuratedBuild.aspects.length }})
              </h3>
              <div class="space-y-1.5">
                <div
                  v-for="a in hub.selectedCuratedBuild.aspects"
                  :key="`${a.id}-${a.slot}`"
                  class="flex items-center justify-between gap-2 border-b border-edge-subtle/60 pb-1.5 text-[13px] leading-[20px]"
                >
                  <span class="flex items-center gap-1.5 font-medium text-rarity-legendary">
                    <img :src="getStaticIconUrl('aspect_icon.png')" alt="威能" class="h-4 w-4 shrink-0 object-contain" />
                    {{ a.name }}
                  </span>
                  <AppBadge tone="info" size="sm">{{ a.slotName || '任意部位' }}</AppBadge>
                </div>
              </div>
            </div>

            <div class="flex flex-wrap items-center justify-between gap-2 border-t border-edge-subtle pt-3">
              <AppButton variant="primary" size="md" @click="handleImportCurated(hub.selectedCuratedBuild.id)">
                <Sparkles class="h-4 w-4" />
                一键导入并同步过滤
              </AppButton>
              <AppButton variant="secondary" size="sm" @click="hub.openCommunityBrowser(hub.selectedCuratedBuild.browseUrl)">
                <Compass class="h-3.5 w-3.5" />
                内置浏览器打开
              </AppButton>
            </div>
          </AppCard>
        </div>
      </div>

      <!-- 3. 外站抓取与导入 -->
      <div v-else class="space-y-4">
        <AppCard variant="panel" padding="md" class="space-y-3">
          <div class="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
                智能识别社区 BD 链接 / 暗黑核 ID
              </h2>
              <p class="mt-0.5 text-[12px] leading-[18px] text-ink-secondary">
                支持暗黑核 (D2Core)、D4Builds、Maxroll、Mobalytics、InfinityBuilds 链接，或直接输入暗黑核 BD ID（如 25I3）。
              </p>
            </div>
            <AppButton variant="secondary" size="sm" @click="hub.openCommunityBrowser()">
              <Globe class="h-3.5 w-3.5" />
              打开内置抓取浏览器
            </AppButton>
          </div>

          <div class="flex flex-col gap-2 sm:flex-row">
            <AppInput
              :model-value="hub.importUrlInput"
              placeholder="粘贴配装链接（如 https://www.d2core.com/d4/planner?bd=25I3）或输入 25I3"
              class="flex-1"
              @update:model-value="handleUrlInputChange"
            />
            <AppButton
              variant="primary"
              size="md"
              :disabled="!hub.detectedUrl?.detected"
              :loading="hub.downloading"
              @click="handleDownloadByUrl"
            >
              <Download class="h-4 w-4" />
              立即后台抓取
            </AppButton>
          </div>

          <div
            v-if="hub.importUrlInput.trim()"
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
              暂未识别为具体 BD 详情页链接，请确认包含完整 bd= 参数、build ID，或直接打开内置浏览器浏览后抓取。
            </span>
          </div>
        </AppCard>

        <!-- 5 大支持站点入口 -->
        <div>
          <h2 class="mb-2 text-[13px] leading-[20px] font-semibold text-ink-secondary">
            支持站点直达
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

        <!-- 已下载本地原稿列表 -->
        <div class="space-y-2">
          <div class="flex items-center justify-between">
            <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
              已抓取本地构筑原稿 ({{ hub.hubData?.localBuilds.length ?? 0 }})
            </h2>
            <span class="text-[12px] leading-[18px] text-ink-muted">
              点击任意分支可立即生成过滤方案并同步浮层
            </span>
          </div>

          <AppEmptyState
            v-if="(hub.hubData?.localBuilds.length ?? 0) === 0"
            title="暂无已抓取的外站原稿"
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
                  @click="hub.removeLocalBuild(item.source, item.id)"
                >
                  <Trash2 class="h-3.5 w-3.5 text-ink-muted" />
                </AppButton>
              </div>

              <div class="flex flex-wrap gap-1.5 border-t border-edge-subtle pt-2">
                <AppButton
                  v-for="variant in item.variants"
                  :key="variant"
                  variant="secondary"
                  size="sm"
                  @click="handleCreateFromLocalVariant(item.source, item.id, variant)"
                >
                  <Layers class="h-3.5 w-3.5 text-ink-gold" />
                  导入「{{ variant }}」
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
      :description="`确认删除方案「${deleteTargetName}」吗？该操作将立即更新 AffixPresets-v2.json 且不可撤销。`"
      confirm-label="确认删除"
      @confirm="confirmDeletePreset"
    >
      <p class="text-[12px] leading-[18px] text-ink-secondary">
        如果你仍需保留配置备份，建议先取消并点击「导出 D4C1 分享码」留存单行备份。
      </p>
    </AppModal>
  </div>
</template>
