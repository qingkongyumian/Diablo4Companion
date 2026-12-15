import { defineStore } from 'pinia';
import { computed, ref } from 'vue';
import { appApi, hubApi, presetsApi } from '@/api/endpoints';
import type {
  BuildsHubDataDto,
  CuratedBuildDto,
  DetectCommunityUrlDto,
  PresetSummary,
} from '@/api/types';
import { useAppStore } from './app';

export type HubSection = 'presets' | 'curated' | 'import';

export const useHubStore = defineStore('hub', () => {
  const appStore = useAppStore();

  const section = ref<HubSection>('presets');
  const loading = ref(false);
  const syncing = ref(false);
  const downloading = ref(false);
  const error = ref<string | null>(null);

  const presets = ref<PresetSummary[]>([]);
  const activePresetName = ref('');
  const hubData = ref<BuildsHubDataDto | null>(null);

  const presetQuery = ref('');
  const curatedQuery = ref('');
  const curatedClassFilter = ref<string>('');
  const curatedPlaystyleFilter = ref<string>('');
  const selectedCuratedId = ref<string>('');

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

  const filteredCuratedBuilds = computed<CuratedBuildDto[]>(() => {
    const list = hubData.value?.curatedBuilds ?? [];
    const q = curatedQuery.value.trim().toLowerCase();
    const cls = curatedClassFilter.value;
    const style = curatedPlaystyleFilter.value;

    return list.filter((b) => {
      if (cls && b.classId !== cls) return false;
      if (style && !b.playstyleTags.includes(style)) return false;
      if (!q) return true;
      const haystack = [
        b.title,
        b.summary,
        b.className,
        b.sourceName,
        ...b.uniques.map((u) => `${u.name} ${u.source}`),
        ...b.aspects.map((a) => a.name),
      ]
        .join(' ')
        .toLowerCase();
      return haystack.includes(q);
    });
  });

  const selectedCuratedBuild = computed<CuratedBuildDto | null>(() => {
    const list = filteredCuratedBuilds.value;
    if (list.length === 0) return null;
    return list.find((b) => b.id === selectedCuratedId.value) ?? list[0];
  });

  async function refreshPresets(): Promise<void> {
    const payload = await presetsApi.list();
    presets.value = payload.presets;
    activePresetName.value = payload.activePresetName;
  }

  async function refreshHubData(): Promise<void> {
    const data = await hubApi.getHubData();
    hubData.value = data;
    if (!selectedCuratedId.value && data.curatedBuilds.length > 0) {
      selectedCuratedId.value = data.curatedBuilds[0].id;
    }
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
    const res = await presetsApi.activate(name);
    activePresetName.value = res.activePresetName;
    presets.value = presets.value.map((p) => ({
      ...p,
      isActive: p.name.toLowerCase() === res.activePresetName.toLowerCase(),
    }));
    await appStore.loadBootstrap();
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
    await appStore.loadBootstrap();
  }

  async function deletePreset(name: string): Promise<void> {
    const res = await presetsApi.delete(name);
    presets.value = res.list.presets;
    activePresetName.value = res.list.activePresetName;
    await appStore.loadBootstrap();
  }

  async function exportShareCode(name: string): Promise<string> {
    const res = await presetsApi.exportCode(name);
    return res.code;
  }

  async function importShareCode(code: string, customName?: string): Promise<string> {
    const res = await presetsApi.importCode(code, customName, true);
    presets.value = res.list.presets;
    activePresetName.value = res.list.activePresetName;
    await appStore.loadBootstrap();
    return res.presetName;
  }

  async function importCuratedBuild(buildId: string): Promise<string> {
    const res = await hubApi.importCurated(buildId, true);
    await refreshPresets();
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
      detectedUrl.value = await hubApi.detectUrl(raw);
    } catch {
      detectedUrl.value = null;
    }
  }

  async function startDownload(raw?: string): Promise<{ sourceName: string; displayId: string }> {
    const target = (raw ?? importUrlInput.value).trim();
    downloading.value = true;
    try {
      const res = await hubApi.downloadByUrl(target);
      return { sourceName: res.sourceName, displayId: res.displayId };
    } finally {
      downloading.value = false;
    }
  }

  async function createPresetFromLocalBuild(source: string, buildId: string, variantName: string): Promise<string> {
    const res = await hubApi.createPresetFromLocalBuild({ source, buildId, variantName, activate: true });
    await refreshPresets();
    await appStore.loadBootstrap();
    return res.presetName;
  }

  async function removeLocalBuild(source: string, buildId: string): Promise<void> {
    await hubApi.removeLocalBuild(source, buildId);
    await refreshHubData();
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

  function initEventListeners(onDownloaded?: (source: string) => void): void {
    if (eventUnsubscribe) return;
    eventUnsubscribe = hubApi.onHubBuildsLoaded(async (payload) => {
      downloading.value = false;
      await refreshHubData();
      onDownloaded?.(payload.source);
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
    downloading,
    error,
    presets,
    activePresetName,
    hubData,
    presetQuery,
    curatedQuery,
    curatedClassFilter,
    curatedPlaystyleFilter,
    selectedCuratedId,
    importUrlInput,
    detectedUrl,
    filteredPresets,
    filteredCuratedBuilds,
    selectedCuratedBuild,
    loadAll,
    refreshPresets,
    refreshHubData,
    activatePreset,
    createPreset,
    renamePreset,
    deletePreset,
    exportShareCode,
    importShareCode,
    importCuratedBuild,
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
