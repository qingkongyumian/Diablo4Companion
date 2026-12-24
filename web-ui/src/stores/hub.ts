import { defineStore } from 'pinia';
import { computed, ref } from 'vue';
import { appApi, hubApi, presetsApi } from '@/api/endpoints';
import type {
  BuildsHubDataDto,
  DetectCommunityUrlDto,
  DownloadCommunityBuildResult,
  PresetSummary,
} from '@/api/types';
import { useAppStore } from './app';

export type HubSection = 'presets' | 'import';

export const useHubStore = defineStore('hub', () => {
  const appStore = useAppStore();

  const section = ref<HubSection>('presets');
  const loading = ref(false);
  const syncing = ref(false);
  const refreshingBuild = ref(false);
  const importMessage = ref('');
  const importFailed = ref(false);
  const downloading = ref(false);
  const error = ref<string | null>(null);

  const presets = ref<PresetSummary[]>([]);
  const activePresetName = ref('');
  const filterPaused = ref(false);
  const hubData = ref<BuildsHubDataDto | null>(null);

  const presetQuery = ref('');

  const importUrlInput = ref('');
  const detectedUrl = ref<DetectCommunityUrlDto | null>(null);

  let eventUnsubscribe: (() => void) | null = null;

  const filteredPresets = computed(() => {
    const q = presetQuery.value.trim().toLowerCase();
    if (!q) return presets.value;
    return presets.value.filter(
      (p) =>
        p.name.toLowerCase().includes(q) ||
        p.className.toLowerCase().includes(q) ||
        p.sourceSite.toLowerCase().includes(q),
    );
  });

  async function refreshPresets(): Promise<void> {
    const payload = await presetsApi.list();
    presets.value = payload.presets;
    activePresetName.value = payload.activePresetName;
    filterPaused.value = Boolean(payload.filterPaused);
  }

  async function refreshHubData(): Promise<void> {
    const data = await hubApi.getHubData();
    hubData.value = data;
  }

  async function loadAll(): Promise<void> {
    loading.value = true;
    error.value = null;
    try {
      await Promise.all([refreshPresets(), refreshHubData()]);
    } catch (err) {
      error.value = err instanceof Error ? err.message : String(err);
    } finally {
      loading.value = false;
    }
  }

  async function activatePreset(name: string): Promise<void> {
    const result = await presetsApi.activate(name, true);
    activePresetName.value = result.activePresetName;
    filterPaused.value = false;
    void appStore.loadBootstrap();
  }

  async function createPreset(name: string, copyFrom?: string): Promise<string> {
    const res = await presetsApi.create(name, copyFrom);
    presets.value = res.list.presets;
    activePresetName.value = res.list.activePresetName;
    await appStore.loadBootstrap();
    return res.presetName;
  }

  async function renamePreset(oldName: string, newName: string): Promise<void> {
    const res = await presetsApi.rename(oldName, newName);
    presets.value = res.list.presets;
    activePresetName.value = res.list.activePresetName;
    await Promise.all([refreshHubData(), appStore.loadBootstrap()]);
  }

  async function deletePresets(names: string[]): Promise<void> {
    if (names.length === 1) await presetsApi.delete(names[0], true);
    else await presetsApi.deleteGroup(names);
    await Promise.all([refreshPresets(), refreshHubData(), appStore.loadBootstrap()]);
  }

  async function setFilterPaused(paused: boolean): Promise<void> {
    const result = await presetsApi.setFilterPaused(paused);
    filterPaused.value = Boolean(result.filterPaused);
  }

  async function importStages(source: string, buildId: string, stageIds: string[], startStageId?: string): Promise<void> {
    const result = await hubApi.importStages({ source, buildId, stageIds, startStageId });
    if (startStageId) {
      if (!result.activePresetName) throw new Error('未收到阶段启动确认，请刷新方案库后重试。');
      activePresetName.value = result.activePresetName;
      filterPaused.value = false;
      void appStore.loadBootstrap();
      return;
    }
    await Promise.all([refreshPresets(), refreshHubData()]);
  }

  async function exportShareCode(name: string): Promise<string> {
    const res = await presetsApi.exportCode(name);
    return res.code;
  }

  async function importShareCode(code: string, customName?: string): Promise<string> {
    const res = await presetsApi.importCode(code, customName, true);
    presets.value = [...res.list.presets];
    activePresetName.value = res.list.activePresetName;
    await appStore.loadBootstrap();
    return res.presetName;
  }

  async function detectUrl(raw: string): Promise<void> {
    importUrlInput.value = raw;
    if (!raw.trim()) {
      detectedUrl.value = null;
      return;
    }
    try {
      const result = await hubApi.detectUrl(raw);
      if (raw === importUrlInput.value) detectedUrl.value = result;
    } catch (error) {
      if (raw !== importUrlInput.value) return;
      detectedUrl.value = null;
      importFailed.value = true;
      importMessage.value = error instanceof Error ? error.message : String(error);
    }
  }

  async function startDownload(raw?: string, activateOnImport = false): Promise<DownloadCommunityBuildResult> {
    const target = (raw ?? importUrlInput.value).trim();
    if (downloading.value) throw new Error('当前构筑仍在导入中');
    downloading.value = true;
    importFailed.value = false;
    const label = detectedUrl.value?.sourceName || '社区网站';
    const start = Date.now();
    const progress = () => {
      importMessage.value = `正在从 ${label} 读取配装 · 已等待 ${Math.floor((Date.now() - start) / 1000)} 秒`;
    };
    progress();
    const timer = setInterval(progress, 1000);
    try {
      const res = await hubApi.downloadByUrl(target, activateOnImport);
      if (!res.imported) throw new Error('未收到导入完成确认，请检查桌面端版本。');
      if (res.activePresetName) {
        importMessage.value = `已导入并启动「${res.activePresetName}」`;
        activePresetName.value = res.activePresetName;
        filterPaused.value = false;
        void appStore.loadBootstrap();
        return res;
      }
      await refreshHubData();
      importMessage.value = `已导入 ${res.sourceName} · ${res.displayId}，可在方案库中选择阶段。`;
      return res;
    } catch (error) {
      importFailed.value = true;
      importMessage.value = `导入失败 · ${error instanceof Error ? error.message : String(error)}`;
      throw error;
    } finally {
      clearInterval(timer);
      downloading.value = false;
    }
  }

  async function createPresetFromLocalBuild(source: string, buildId: string, variantName: string): Promise<string> {
    const res = await hubApi.createPresetFromLocalBuild({ source, buildId, variantName, activate: false });
    await activatePreset(res.presetName);
    return res.presetName;
  }

  async function removeLocalBuild(source: string, buildId: string): Promise<void> {
    await hubApi.removeLocalBuild(source, buildId);
    await refreshHubData();
  }

  async function refreshBuild(source: string, buildId: string) {
    refreshingBuild.value = true;
    try {
      const result = await hubApi.refreshBuild(source, buildId);
      await Promise.all([refreshPresets(), refreshHubData()]);
      return result;
    } finally {
      refreshingBuild.value = false;
    }
  }

  async function syncRemoteData(): Promise<string> {
    syncing.value = true;
    try {
      const res = await hubApi.syncRemoteData();
      if (res.anyFileUpdated) {
        await refreshHubData();
      }
      return res.message;
    } finally {
      syncing.value = false;
    }
  }

  async function openCommunityBrowser(url?: string): Promise<void> {
    await hubApi.openCommunityBrowser(url);
  }

  async function openExternalUrl(url: string): Promise<void> {
    await appApi.openExternal(url);
  }

  function initEventListeners(): void {
    if (eventUnsubscribe) return;
    eventUnsubscribe = hubApi.onHubBuildsLoaded(async () => {
      if (!downloading.value) {
        try { await Promise.all([refreshHubData(), refreshPresets()]); }
        catch (err) { error.value = err instanceof Error ? err.message : String(err); }
      }
    });
  }

  function disposeEventListeners(): void {
    eventUnsubscribe?.();
    eventUnsubscribe = null;
  }

  return {
    section,
    loading,
    syncing,
    refreshingBuild,
    refreshBuild,
    downloading,
    importMessage,
    importFailed,
    error,
    presets,
    activePresetName,
    filterPaused,
    hubData,
    presetQuery,
    importUrlInput,
    detectedUrl,
    filteredPresets,
    loadAll,
    refreshPresets,
    refreshHubData,
    activatePreset,
    createPreset,
    renamePreset,
    deletePresets,
    setFilterPaused,
    importStages,
    exportShareCode,
    importShareCode,
    detectUrl,
    startDownload,
    createPresetFromLocalBuild,
    removeLocalBuild,
    syncRemoteData,
    openCommunityBrowser,
    openExternalUrl,
    initEventListeners,
    disposeEventListeners,
  };
});
