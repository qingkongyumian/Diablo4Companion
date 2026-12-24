import { buildLibrary, preferredRow, type LibraryGroup } from '@/lib/buildLibrary';
import type { ReviewBuffer } from '@/lib/buildReview';
import { defineStore } from 'pinia';
import { computed, ref } from 'vue';
import { advisorApi, buildsApi, hubApi, presetsApi, snapshotApi } from '@/api/endpoints';
import type {
  AdvisorStateDto,
  PresetSummary,
  LocalCommunityBuildDto,
  SnapshotDiagnosticsPayload,
  StudioContextDto,
} from '@/api/types';

export type StudioTabKey =
  | 'overview'
  | 'skills'
  | 'paragon'
  | 'warplan'
  | 'guide'
  | 'affixes'
  | 'compare';

export const useStudioStore = defineStore('studio', () => {
  const reviews = ref(new Map<string, ReviewBuffer>());
  function reviewFor(profile: string) {
    if (!reviews.value.has(profile)) reviews.value.set(profile, { manual: {}, drafts: {} });
    return reviews.value.get(profile)!;
  }

  const presets = ref<PresetSummary[]>([]);
  const communityBuilds = ref<LocalCommunityBuildDto[]>([]);
  const library = computed(() => buildLibrary(presets.value, communityBuilds.value));
  const activePresetName = ref('');
  const context = ref<StudioContextDto | null>(null);
  const diagnostics = ref<SnapshotDiagnosticsPayload | null>(null);
  const advisorState = ref<AdvisorStateDto | null>(null);
  const activeTab = ref<StudioTabKey>('overview');
  const drawerOpen = ref(false);
  const selectedSlotKey = ref<string | null>(null);
  const focusedParagonBoardKey = ref<string>('');
  const checkedParagonNodes = ref<Record<string, boolean>>({});
  const loading = ref(false);
  const switchingVariant = ref(false);
  const error = ref<string | null>(null);

  let unbindSlot: (() => void) | null = null;
  let unbindCapture: (() => void) | null = null;
  let unbindBuildsLoaded: (() => void) | null = null;
  let unbindAdvisorScan: (() => void) | null = null;
  let realtimeReady = false;
  let contextRequest = 0;
  let diagnosticsRequest = 0;

  const isCapturing = computed(() => diagnostics.value?.isCapturing ?? false);
  const activePresetSummary = computed(
    () => presets.value.find((p) => p.name === activePresetName.value) ?? null,
  );

  function paragonStorageKey(): string {
    const bid = context.value?.buildId || 'default';
    const vname = context.value?.paragonProgressVariantName || context.value?.variantName || 'default';
    return `d4c:paragon:${bid}:${vname}`;
  }

  function loadCheckedParagonFromStorage() {
    if (typeof window === 'undefined') return;
    try {
      const raw = window.localStorage.getItem(paragonStorageKey());
      checkedParagonNodes.value = raw ? (JSON.parse(raw) as Record<string, boolean>) : {};
    } catch {
      checkedParagonNodes.value = {};
    }
  }

  function persistCheckedParagon() {
    if (typeof window === 'undefined') return;
    try {
      window.localStorage.setItem(paragonStorageKey(), JSON.stringify(checkedParagonNodes.value));
    } catch {
      // Ignore quota errors
    }
  }

  function paragonNodeKey(boardKey: string, row: number, col: number): string {
    return `${boardKey}:${row}:${col}`;
  }

  function isParagonNodeChecked(boardKey: string, row: number, col: number): boolean {
    return Boolean(checkedParagonNodes.value[paragonNodeKey(boardKey, row, col)]);
  }

  function toggleParagonNodeChecked(boardKey: string, row: number, col: number): void {
    const key = paragonNodeKey(boardKey, row, col);
    const next = { ...checkedParagonNodes.value };
    if (next[key]) {
      delete next[key];
    } else {
      next[key] = true;
    }
    checkedParagonNodes.value = next;
    persistCheckedParagon();
  }

  async function refreshPresets() {
    const [res, hub] = await Promise.all([presetsApi.list(), hubApi.getHubData()]);
    communityBuilds.value = hub.localBuilds;
    presets.value = res.presets;
    activePresetName.value = res.activePresetName;
  }

  async function loadContext(presetName?: string, variantName?: string) {
    const request = ++contextRequest;
    loading.value = true;
    error.value = null;
    try {
      const ctx = await buildsApi.getStudioContext({ presetName, variantName });
      if (request !== contextRequest) return;
      context.value = ctx;
      if (!focusedParagonBoardKey.value || !ctx.paragon.boards.some((b) => b.boardKey === focusedParagonBoardKey.value)) {
        focusedParagonBoardKey.value = ctx.paragon.boards[0]?.boardKey ?? '';
      }
      if (!selectedSlotKey.value || !ctx.slots.some((s) => s.slotKey === selectedSlotKey.value)) {
        selectedSlotKey.value = ctx.slots[0]?.slotKey ?? null;
      }
      loadCheckedParagonFromStorage();
    } catch (err) {
      if (request === contextRequest) error.value = err instanceof Error ? err.message : String(err);
    } finally {
      if (request === contextRequest) loading.value = false;
    }
  }

  async function loadDiagnostics() {
    const request = ++diagnosticsRequest;
    const target = context.value;
    try {
      const targetPreset = target?.presetName || activePresetName.value || undefined;
      const result = await snapshotApi.getDiagnostics(targetPreset);
      if (request === diagnosticsRequest && context.value === target) diagnostics.value = result;
    } catch (err) {
      if (request === diagnosticsRequest) error.value = err instanceof Error ? err.message : String(err);
    }
  }

  async function loadAdvisorState() {
    try {
      advisorState.value = await advisorApi.getState();
    } catch {
      // Non-fatal in diagnostics-only test contexts
    }
  }

  async function saveManualSections(sections: {
    charms?: string;
    skills?: string;
    paragon?: string;
    warPlans?: string;
  }) {
    advisorState.value = await advisorApi.saveManualSections({ ...sections, profile: diagnostics.value?.activeProfile });
    await loadDiagnostics();
  }

  async function startPageScan() {
    advisorState.value = await advisorApi.startPageScan();
  }

  async function stopPageScan() {
    advisorState.value = await advisorApi.stopPageScan();
  }

  async function confirmPageDraft(pageIndex: number, text?: string, sourceDraft?: string) {
    advisorState.value = await advisorApi.confirmPageDraft(pageIndex, text, diagnostics.value?.activeProfile, sourceDraft);
    await loadDiagnostics();
  }

  async function initialize() {
    loading.value = true;
    error.value = null;
    try {
      await refreshPresets();
      await loadContext(activePresetName.value || undefined);
      await Promise.all([loadDiagnostics(), loadAdvisorState()]);
    } finally {
      loading.value = false;
    }
  }

  async function activatePreset(target: string | LibraryGroup) {
    if (switchingVariant.value) return;
    switchingVariant.value = true;
    ++contextRequest;
    ++diagnosticsRequest;
    try {
      const group = typeof target === 'string' ? undefined : target;
      const row = group && preferredRow(group);
      let name: string;
      if (group?.build && row && !row.preset) {
        const result = await hubApi.importStages({
          source: group.build.source,
          buildId: group.build.id,
          stageIds: group.rows.map(row => row.id),
          startStageId: row.id,
        });
        if (!result.activePresetName) throw new Error('未收到构筑启动确认。');
        name = result.activePresetName;
      } else {
        const preset = typeof target === 'string' ? target : row?.preset?.name;
        if (!preset) throw new Error('构筑已变更，请重新选择。');
        const result = await presetsApi.activate(preset, true);
        name = result.activePresetName;
      }
      activePresetName.value = name;
      await refreshPresets();
      await loadContext(name);
      await loadDiagnostics();
    } finally {
      switchingVariant.value = false;
    }
  }

  async function switchVariant(variantName: string, syncFilter = true, stageId?: string) {
    if (switchingVariant.value) return;
    switchingVariant.value = true;
    ++contextRequest;
    ++diagnosticsRequest;
    try {
      const ctx = await buildsApi.switchVariant({
        buildId: context.value?.buildId,
        presetName: context.value?.presetName,
        variantName,
        stageId,
        syncFilter,
      });
      ++contextRequest;
      loading.value = false;
      context.value = ctx;
      diagnostics.value = null;
      if (!ctx.slots.some((slot) => slot.slotKey === selectedSlotKey.value)) {
        selectedSlotKey.value = ctx.slots[0]?.slotKey ?? null;
        drawerOpen.value = false;
      }
      focusedParagonBoardKey.value = ctx.paragon.boards[0]?.boardKey ?? '';
      loadCheckedParagonFromStorage();
      await refreshPresets();
      await loadDiagnostics();
    } finally {
      switchingVariant.value = false;
    }
  }

  async function setFilterPaused(paused: boolean) {
    const result = await presetsApi.setFilterPaused(paused);
    if (context.value) context.value = { ...context.value, filterPaused: Boolean(result.filterPaused) };
  }

  async function toggleCapture() {
    const res = await snapshotApi.toggleCapture();
    if (diagnostics.value) {
      diagnostics.value = { ...diagnostics.value, isCapturing: res.isCapturing };
    }
  }

  async function createProfile(name: string) {
    diagnostics.value = await snapshotApi.createProfile(name, context.value?.presetName);
    await loadAdvisorState();
    await loadContext(context.value?.presetName);
  }

  async function switchProfile(name: string) {
    diagnostics.value = await snapshotApi.switchProfile(name, context.value?.presetName);
    await loadAdvisorState();
    await loadContext(context.value?.presetName);
  }

  async function deleteProfile(name: string) {
    const res = await snapshotApi.deleteProfile(name, context.value?.presetName);
    if (res.deleted) reviews.value.delete(name);
    diagnostics.value = res.diagnostics;
    await loadAdvisorState();
    await loadContext(context.value?.presetName);
  }

  async function toggleSlotLock(slotKey: string) {
    diagnostics.value = await snapshotApi.toggleLock(slotKey, context.value?.presetName);
    await loadContext(context.value?.presetName);
  }

  async function updateAffixValue(slotKey: string, affixIndex: number, newValue: number) {
    diagnostics.value = await snapshotApi.updateAffixValue(
      slotKey,
      affixIndex,
      newValue,
      context.value?.presetName,
    );
    await loadContext(context.value?.presetName);
  }

  async function swapRings() {
    diagnostics.value = await snapshotApi.swapRings(context.value?.presetName);
    await loadContext(context.value?.presetName);
  }

  async function removeSlot(slotKey: string) {
    diagnostics.value = await snapshotApi.removeSlot(slotKey, context.value?.presetName);
    await loadContext(context.value?.presetName);
  }

  async function clearSnapshot() {
    diagnostics.value = await snapshotApi.clear(context.value?.presetName);
    await loadContext(context.value?.presetName);
  }

  async function saveWarPlanProgress(treeKey: string, history: number[]) {
    await buildsApi.saveWarPlanProgress(treeKey, history);
    if (context.value) {
      const trees = context.value.warPlan.trees.map((t) =>
        t.key === treeKey ? { ...t, userHistory: [...history] } : t,
      );
      context.value = {
        ...context.value,
        warPlan: { ...context.value.warPlan, trees },
      };
    }
  }

  function jumpToParagonBoard(boardKey: string) {
    focusedParagonBoardKey.value = boardKey;
    activeTab.value = 'paragon';
  }

  function openSlotInDrawer(slotKey: string) {
    selectedSlotKey.value = slotKey;
    drawerOpen.value = true;
  }

  function initRealtimeListeners() {
    if (realtimeReady) return;
    realtimeReady = true;
    unbindSlot = snapshotApi.onSlotUpdated(() => {
      if (!switchingVariant.value) void loadContext(context.value?.presetName).then(loadDiagnostics);
    });
    unbindCapture = snapshotApi.onCaptureStateChanged((ev) => {
      if (diagnostics.value) {
        diagnostics.value = { ...diagnostics.value, isCapturing: ev.isCapturing };
      }
    });
    unbindBuildsLoaded = buildsApi.onBuildsLoaded(() => {
      if (!switchingVariant.value) void Promise.all([loadContext(context.value?.presetName), refreshPresets()]).then(loadDiagnostics);
    });
    unbindAdvisorScan = advisorApi.onScanUpdated((state) => {
      if (!state.profile || state.profile === diagnostics.value?.activeProfile) advisorState.value = state;
    });
  }

  function disposeRealtimeListeners() {
    unbindSlot?.();
    unbindCapture?.();
    unbindBuildsLoaded?.();
    unbindAdvisorScan?.();
    unbindSlot = null;
    unbindCapture = null;
    unbindBuildsLoaded = null;
    unbindAdvisorScan = null;
    realtimeReady = false;
  }

  return {
    presets,
    library,
    activePresetName,
    activePresetSummary,
    context,
    diagnostics,
    advisorState,
    activeTab,
    drawerOpen,
    selectedSlotKey,
    focusedParagonBoardKey,
    checkedParagonNodes,
    isCapturing,
    loading,
    switchingVariant,
    error,
    paragonNodeKey,
    isParagonNodeChecked,
    toggleParagonNodeChecked,
    initialize,
    reviews,
    reviewFor,
    refreshPresets,
    loadContext,
    loadDiagnostics,
    loadAdvisorState,
    saveManualSections,
    startPageScan,
    stopPageScan,
    confirmPageDraft,
    activatePreset,
    switchVariant,
    setFilterPaused,
    toggleCapture,
    createProfile,
    switchProfile,
    deleteProfile,
    toggleSlotLock,
    updateAffixValue,
    swapRings,
    removeSlot,
    clearSnapshot,
    saveWarPlanProgress,
    jumpToParagonBoard,
    openSlotInDrawer,
    initRealtimeListeners,
    disposeRealtimeListeners,
  };
});
