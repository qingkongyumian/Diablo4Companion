import { rpcBridge } from './transport';
import type {
  AdvisorAnswerDto,
  AdvisorDetailMode,
  AdvisorFocusMode,
  AdvisorPromptResultDto,
  AdvisorStateDto,
  AdvisorTurnItem,
  AffixCatalogDto,
  BootstrapPayload,
  BossPartyStatePayload,
  BuildsHubDataDto,
  CommunityBuildSyncDto,
  CaptureStateChangedEvent,
  CompareStatePayload,
  DetectCommunityUrlDto,
  DownloadCommunityBuildResult,
  EnchantPoolResultDto,
  OpenPathResult,
  OverlayFeedbackResult,
  OverlayOpenToolResult,
  OverlayRuntimeStateDto,
  OverlayToolWindowTarget,
  PresetCreateResult,
  PresetDeleteResult,
  PresetExportCodeResult,
  PresetImportCodeResult,
  PresetRenameResult,
  PresetRulesDto,
  PresetsListPayload,
  RemoteDataSyncResultDto,
  RunewordCraftReportDto,
  SeasonOverviewDto,
  SettingsPayloadDto,
  SnapshotDiagnosticsPayload,
  SnapshotSlotUpdatedEvent,
  StudioContextDto,
  TelemetrySnapshotDto,
  TradeListPayloadDto,
  UpdateInfoDto,
  WindowControlAction,
  WindowStatePayload,
  WorkbenchCategory,
  WorldEventsPayloadDto,
} from './types';

export const appApi = {
  getBootstrap(): Promise<BootstrapPayload> {
    return rpcBridge.invoke<BootstrapPayload>('app.getBootstrap');
  },

  windowControl(action: WindowControlAction): Promise<WindowStatePayload> {
    return rpcBridge.invoke<WindowStatePayload>('app.windowControl', { action });
  },

  openExternal(url: string): Promise<OpenPathResult> {
    return rpcBridge.invoke<OpenPathResult>('app.openExternal', { url });
  },

  openPath(target: 'config' | 'cache' | 'logs' | 'webui'): Promise<OpenPathResult> {
    return rpcBridge.invoke<OpenPathResult>('app.openPath', { target });
  },

  onWindowStateChanged(handler: (state: WindowStatePayload) => void): () => void {
    return rpcBridge.on<WindowStatePayload>('window.stateChanged', handler);
  },

  onUpdateAvailable(handler: (info: UpdateInfoDto) => void): () => void {
    return rpcBridge.on<UpdateInfoDto>('app.updateAvailable', handler);
  },
};

export const presetsApi = {
  list(): Promise<PresetsListPayload> {
    return rpcBridge.invoke<PresetsListPayload>('presets.list');
  },

  activate(name: string, resumeFilter = false): Promise<{ activePresetName: string }> {
    return rpcBridge.invoke<{ activePresetName: string }>('presets.activate', { name, resumeFilter });
  },

  create(name: string, copyFrom?: string): Promise<PresetCreateResult> {
    return rpcBridge.invoke<PresetCreateResult>('presets.create', { name, copyFrom });
  },

  rename(oldName: string, newName: string): Promise<PresetRenameResult> {
    return rpcBridge.invoke<PresetRenameResult>('presets.rename', { oldName, newName });
  },

  delete(name: string, pauseOnDelete = false): Promise<PresetDeleteResult> {
    return rpcBridge.invoke<PresetDeleteResult>('presets.delete', { name, pauseOnDelete });
  },

  deleteGroup(names: string[]): Promise<PresetDeleteResult> {
    return rpcBridge.invoke<PresetDeleteResult>('presets.deleteGroup', { names });
  },

  updateStageProgress(name: string, patch: { slotKey?: string; completed?: boolean; favorite?: boolean }): Promise<{ completedSlots: string[]; favorite: boolean }> {
    return rpcBridge.invoke('presets.updateStageProgress', { name, ...patch });
  },

  setFilterPaused(paused: boolean): Promise<PresetsListPayload> {
    return rpcBridge.invoke<PresetsListPayload>('presets.setFilterPaused', { paused });
  },

  exportCode(name: string): Promise<PresetExportCodeResult> {
    return rpcBridge.invoke<PresetExportCodeResult>('presets.exportCode', { name });
  },

  importCode(code: string, customName?: string, activate = true): Promise<PresetImportCodeResult> {
    return rpcBridge.invoke<PresetImportCodeResult>('presets.importCode', {
      code,
      customName,
      activate,
    });
  },
};

export const hubApi = {
  getHubData(): Promise<BuildsHubDataDto> {
    return rpcBridge.invoke<BuildsHubDataDto>('builds.getHubData');
  },

  importCurated(buildId: string, activate = true): Promise<{ presetName: string }> {
    return rpcBridge.invoke<{ presetName: string }>('builds.importCurated', { buildId, activate });
  },

  detectUrl(url: string): Promise<DetectCommunityUrlDto> {
    return rpcBridge.invoke<DetectCommunityUrlDto>('builds.detectUrl', { url });
  },

  downloadByUrl(url: string, activateOnImport = false): Promise<DownloadCommunityBuildResult> {
    return rpcBridge.invoke<DownloadCommunityBuildResult>('builds.downloadByUrl', { url, activateOnImport });
  },

  refreshBuild(source: string, buildId: string): Promise<CommunityBuildSyncDto> {
    return rpcBridge.invoke('builds.refreshCommunityBuild', { source, buildId });
  },

  createPresetFromLocalBuild(params: {
    source: string;
    buildId: string;
    variantName: string;
    presetName?: string;
    activate?: boolean;
  }): Promise<{ presetName: string }> {
    return rpcBridge.invoke<{ presetName: string }>('builds.createPresetFromLocalBuild', params);
  },

  importStages(params: { source: string; buildId: string; stageIds: string[]; startStageId?: string }): Promise<{ activePresetName?: string }> {
    return rpcBridge.invoke('builds.importStages', params);
  },

  removeLocalBuild(source: string, buildId: string): Promise<{ removed: boolean }> {
    return rpcBridge.invoke<{ removed: boolean }>('builds.removeLocalBuild', { source, buildId });
  },

  syncRemoteData(): Promise<RemoteDataSyncResultDto> {
    return rpcBridge.invoke<RemoteDataSyncResultDto>('builds.syncRemoteData');
  },

  openCommunityBrowser(url?: string): Promise<{ opened: boolean; url: string }> {
    return rpcBridge.invoke<{ opened: boolean; url: string }>('builds.openCommunityBrowser', url ? { url } : undefined);
  },

  onHubBuildsLoaded(handler: (payload: { source: string; timestampUtc: string }) => void): () => void {
    return rpcBridge.on<{ source: string; timestampUtc: string }>('hub.buildsLoaded', handler);
  },
};

export const affixesApi = {
  getCatalog(): Promise<AffixCatalogDto> {
    return rpcBridge.invoke<AffixCatalogDto>('affixes.getCatalog');
  },

  getPresetRules(presetName?: string): Promise<PresetRulesDto> {
    return rpcBridge.invoke<PresetRulesDto>('affixes.getPresetRules', presetName ? { presetName } : undefined);
  },

  toggleSlotMatrix(params: {
    presetName?: string;
    category: WorkbenchCategory;
    id: string;
    type?: string;
    enabled: boolean;
    isGreater?: boolean;
    isTempered?: boolean;
    isImplicit?: boolean;
    isAnyType?: boolean;
    colorKey?: string;
  }): Promise<PresetRulesDto> {
    return rpcBridge.invoke<PresetRulesDto>('affixes.toggleSlotMatrix', params);
  },

  updateRuleColor(params: {
    presetName?: string;
    category: WorkbenchCategory;
    id: string;
    type?: string;
    isGreater?: boolean;
    isTempered?: boolean;
    isImplicit?: boolean;
    colorKey: string;
  }): Promise<PresetRulesDto> {
    return rpcBridge.invoke<PresetRulesDto>('affixes.updateRuleColor', params);
  },

  setRuleFlags(params: {
    presetName?: string;
    id: string;
    type: string;
    isGreater?: boolean;
    isTempered?: boolean;
    isImplicit?: boolean;
    isAnyType?: boolean;
  }): Promise<PresetRulesDto> {
    return rpcBridge.invoke<PresetRulesDto>('affixes.setRuleFlags', params);
  },

  setMinimalValue(id: string, minimalValue: number): Promise<{ id: string; minimalValue: number }> {
    return rpcBridge.invoke<{ id: string; minimalValue: number }>('affixes.setMinimalValue', { id, minimalValue });
  },

  setSigilTier(id: string, tier: string): Promise<{ id: string; tier: string }> {
    return rpcBridge.invoke<{ id: string; tier: string }>('affixes.setSigilTier', { id, tier });
  },

  getEnchantPool(slotKey: string, classIndex?: number, query?: string): Promise<EnchantPoolResultDto> {
    return rpcBridge.invoke<EnchantPoolResultDto>('affixes.getEnchantPool', {
      slotKey,
      classIndex,
      query,
    });
  },
};

export const buildsApi = {
  getStudioContext(params?: {
    presetName?: string;
    variantName?: string;
  }): Promise<StudioContextDto> {
    return rpcBridge.invoke<StudioContextDto>('builds.getStudioContext', params);
  },

  switchVariant(params: {
    buildId?: string;
    presetName?: string;
    variantName?: string;
    stageId?: string;
    syncFilter?: boolean;
  }): Promise<StudioContextDto> {
    return rpcBridge.invoke<StudioContextDto>('builds.switchVariant', params);
  },

  saveWarPlanProgress(treeKey: string, history: number[]): Promise<{ ok: boolean; treeKey: string; count: number }> {
    return rpcBridge.invoke<{ ok: boolean; treeKey: string; count: number }>('builds.saveWarPlanProgress', {
      treeKey,
      history,
    });
  },

  onBuildStarted(handler: (payload: { presetName: string }) => void): () => void {
    return rpcBridge.on('builds.started', handler);
  },

  onBuildsLoaded(handler: (payload: { count: number; timestampUtc: string }) => void): () => void {
    return rpcBridge.on<{ count: number; timestampUtc: string }>('builds.loaded', handler);
  },
};

export const snapshotApi = {
  getDiagnostics(presetName?: string): Promise<SnapshotDiagnosticsPayload> {
    return rpcBridge.invoke<SnapshotDiagnosticsPayload>(
      'snapshot.getDiagnostics',
      presetName ? { presetName } : undefined,
    );
  },

  toggleCapture(enabled?: boolean): Promise<{ isCapturing: boolean }> {
    return rpcBridge.invoke<{ isCapturing: boolean }>(
      'snapshot.toggleCapture',
      typeof enabled === 'boolean' ? { enabled } : undefined,
    );
  },

  createProfile(name: string, presetName?: string): Promise<SnapshotDiagnosticsPayload> {
    return rpcBridge.invoke<SnapshotDiagnosticsPayload>('snapshot.createProfile', { name, presetName });
  },

  switchProfile(name: string, presetName?: string): Promise<SnapshotDiagnosticsPayload> {
    return rpcBridge.invoke<SnapshotDiagnosticsPayload>('snapshot.switchProfile', { name, presetName });
  },

  deleteProfile(name: string, presetName?: string): Promise<{ deleted: boolean; diagnostics: SnapshotDiagnosticsPayload }> {
    return rpcBridge.invoke<{ deleted: boolean; diagnostics: SnapshotDiagnosticsPayload }>('snapshot.deleteProfile', {
      name,
      presetName,
    });
  },

  toggleLock(slotKey: string, presetName?: string): Promise<SnapshotDiagnosticsPayload> {
    return rpcBridge.invoke<SnapshotDiagnosticsPayload>('snapshot.toggleLock', { slotKey, presetName });
  },

  updateAffixValue(
    slotKey: string,
    affixIndex: number,
    newValue: number,
    presetName?: string,
  ): Promise<SnapshotDiagnosticsPayload> {
    return rpcBridge.invoke<SnapshotDiagnosticsPayload>('snapshot.updateAffixValue', {
      slotKey,
      affixIndex,
      newValue,
      presetName,
    });
  },

  swapRings(presetName?: string): Promise<SnapshotDiagnosticsPayload> {
    return rpcBridge.invoke<SnapshotDiagnosticsPayload>('snapshot.swapRings', { presetName });
  },

  removeSlot(slotKey: string, presetName?: string): Promise<SnapshotDiagnosticsPayload> {
    return rpcBridge.invoke<SnapshotDiagnosticsPayload>('snapshot.removeSlot', { slotKey, presetName });
  },

  clear(presetName?: string): Promise<SnapshotDiagnosticsPayload> {
    return rpcBridge.invoke<SnapshotDiagnosticsPayload>('snapshot.clear', { presetName });
  },

  onSlotUpdated(handler: (payload: SnapshotSlotUpdatedEvent) => void): () => void {
    return rpcBridge.on<SnapshotSlotUpdatedEvent>('snapshot.slotUpdated', handler);
  },

  onCaptureStateChanged(handler: (payload: CaptureStateChangedEvent) => void): () => void {
    return rpcBridge.on<CaptureStateChangedEvent>('snapshot.captureStateChanged', handler);
  },
};

export const seasonApi = {
  getOverview(): Promise<SeasonOverviewDto> {
    return rpcBridge.invoke<SeasonOverviewDto>('season.getOverview');
  },

  toggleMilestone(id: string, completed?: boolean): Promise<SeasonOverviewDto> {
    return rpcBridge.invoke<SeasonOverviewDto>('season.toggleMilestone', { id, completed });
  },

  setStageOverride(stageKey: string): Promise<SeasonOverviewDto> {
    return rpcBridge.invoke<SeasonOverviewDto>('season.setStageOverride', { stageKey });
  },

  setSelectedClass(classId: string): Promise<SeasonOverviewDto> {
    return rpcBridge.invoke<SeasonOverviewDto>('season.setSelectedClass', { classId });
  },

  resetProgress(): Promise<SeasonOverviewDto> {
    return rpcBridge.invoke<SeasonOverviewDto>('season.resetProgress');
  },

  toggleLootTarget(key: string, field: 'acquired' | 'pinned', enabled?: boolean): Promise<SeasonOverviewDto> {
    return rpcBridge.invoke<SeasonOverviewDto>('season.toggleLootTarget', { key, field, enabled });
  },
};

export const settingsApi = {
  getAll(): Promise<SettingsPayloadDto> {
    return rpcBridge.invoke<SettingsPayloadDto>('settings.getAll');
  },

  update(patch: Record<string, unknown>): Promise<SettingsPayloadDto> {
    return rpcBridge.invoke<SettingsPayloadDto>('settings.update', { patch });
  },

  setHotkeyRecording(paused: boolean): Promise<{ paused: boolean }> {
    return rpcBridge.invoke<{ paused: boolean }>('settings.setHotkeyRecording', { paused });
  },

  updateHotkey(params: {
    id: string;
    isEnabled?: boolean;
    key?: string;
    modifiers?: string;
  }): Promise<SettingsPayloadDto> {
    return rpcBridge.invoke<SettingsPayloadDto>('settings.updateHotkey', params);
  },

  downloadSystemPreset(fileName: string): Promise<{ started: boolean; fileName: string }> {
    return rpcBridge.invoke<{ started: boolean; fileName: string }>('settings.downloadSystemPreset', { fileName });
  },
};

export const telemetryApi = {
  getSnapshot(): Promise<TelemetrySnapshotDto> {
    return rpcBridge.invoke<TelemetrySnapshotDto>('telemetry.getSnapshot');
  },

  farmingControl(action: 'start' | 'pause' | 'lap' | 'finish'): Promise<TelemetrySnapshotDto> {
    return rpcBridge.invoke<TelemetrySnapshotDto>('telemetry.farmingControl', { action });
  },

  perfControl(action: 'start' | 'stop' | 'reset' | 'sample'): Promise<TelemetrySnapshotDto> {
    return rpcBridge.invoke<TelemetrySnapshotDto>('telemetry.perfControl', { action });
  },

  recordFeedback(note?: string): Promise<{
    result: { success: boolean; totalRecordedCount: number; bundleDirectory: string; summaryMessage: string };
    snapshot: TelemetrySnapshotDto;
  }> {
    return rpcBridge.invoke('telemetry.recordFeedback', { note });
  },

  openFeedbackFolder(): Promise<{ opened: boolean; path: string }> {
    return rpcBridge.invoke<{ opened: boolean; path: string }>('telemetry.openFeedbackFolder');
  },

  onUpdated(handler: (payload: TelemetrySnapshotDto) => void): () => void {
    return rpcBridge.on<TelemetrySnapshotDto>('telemetry.updated', handler);
  },
};

export const tradeApi = {
  list(): Promise<TradeListPayloadDto> {
    return rpcBridge.invoke<TradeListPayloadDto>('trade.list');
  },

  add(params: {
    itemType: string;
    value: string;
    affixes: { id: string; isGreater: boolean }[];
  }): Promise<TradeListPayloadDto> {
    return rpcBridge.invoke<TradeListPayloadDto>('trade.add', params);
  },

  update(params: {
    index: number;
    itemType?: string;
    value?: string;
    affixes?: { id: string; isGreater: boolean }[];
  }): Promise<TradeListPayloadDto> {
    return rpcBridge.invoke<TradeListPayloadDto>('trade.update', params);
  },

  remove(index: number): Promise<TradeListPayloadDto> {
    return rpcBridge.invoke<TradeListPayloadDto>('trade.delete', { index });
  },

  setOverlayEnabled(enabled: boolean): Promise<TradeListPayloadDto> {
    return rpcBridge.invoke<TradeListPayloadDto>('trade.setOverlayEnabled', { enabled });
  },
};

export const eventsApi = {
  getWorldEvents(): Promise<WorldEventsPayloadDto> {
    return rpcBridge.invoke<WorldEventsPayloadDto>('events.getWorldEvents');
  },
};

export const toolsApi = {
  getCompareState(): Promise<CompareStatePayload> {
    return rpcBridge.invoke<CompareStatePayload>('tools.compare.getState');
  },

  controlCompare(action: 'idle' | 'captureA' | 'captureB' | 'auto' | 'swap' | 'clear'): Promise<CompareStatePayload> {
    return rpcBridge.invoke<CompareStatePayload>('tools.compare.control', { action });
  },

  onCompareUpdated(handler: (payload: CompareStatePayload) => void): () => void {
    return rpcBridge.on<CompareStatePayload>('tools.compareUpdated', handler);
  },

  getBossPartyState(): Promise<BossPartyStatePayload> {
    return rpcBridge.invoke<BossPartyStatePayload>('tools.bossParty.getState');
  },

  bossPartyAction(params: {
    action: 'setBoss' | 'updateMember' | 'recordTurn' | 'recordMember' | 'undo' | 'mythic' | 'reset';
    bossName?: string;
    index?: number;
    name?: string;
    remainingSets?: number;
    delta?: number;
  }): Promise<BossPartyStatePayload> {
    return rpcBridge.invoke<BossPartyStatePayload>('tools.bossParty.action', params);
  },

  onBossPartyUpdated(handler: (payload: BossPartyStatePayload) => void): () => void {
    return rpcBridge.on<BossPartyStatePayload>('tools.bossPartyUpdated', handler);
  },

  getRunesReport(): Promise<RunewordCraftReportDto> {
    return rpcBridge.invoke<RunewordCraftReportDto>('tools.runes.getReport');
  },

  setRuneOwnedCount(runeId: string, count: number): Promise<RunewordCraftReportDto> {
    return rpcBridge.invoke<RunewordCraftReportDto>('tools.runes.setOwnedCount', { runeId, count });
  },
};

export const advisorApi = {
  getState(): Promise<AdvisorStateDto> {
    return rpcBridge.invoke<AdvisorStateDto>('advisor.getState');
  },

  generatePrompt(params: {
    presetName?: string;
    detail?: AdvisorDetailMode;
    focus?: AdvisorFocusMode;
    focusSlot?: string;
    context?: string;
    history?: AdvisorTurnItem[];
  }): Promise<AdvisorPromptResultDto> {
    return rpcBridge.invoke<AdvisorPromptResultDto>('advisor.generatePrompt', params);
  },

  copyPrompt(params: {
    presetName?: string;
    detail?: AdvisorDetailMode;
    focus?: AdvisorFocusMode;
    focusSlot?: string;
    context?: string;
    history?: AdvisorTurnItem[];
  }): Promise<{ copied: boolean; charCount: number; prompt: string }> {
    return rpcBridge.invoke('advisor.copyPrompt', params);
  },

  copyGapReport(presetName?: string): Promise<{ copied: boolean; text: string }> {
    return rpcBridge.invoke('advisor.copyGapReport', presetName ? { presetName } : {});
  },

  openChatGpt(params: {
    presetName?: string;
    detail?: AdvisorDetailMode;
    focus?: AdvisorFocusMode;
    focusSlot?: string;
    context?: string;
    history?: AdvisorTurnItem[];
  }): Promise<{ copied: boolean; desktop: boolean; charCount: number }> {
    return rpcBridge.invoke('advisor.openChatGpt', params);
  },

  askCodex(params: {
    presetName?: string;
    detail?: AdvisorDetailMode;
    focus?: AdvisorFocusMode;
    focusSlot?: string;
    context?: string;
    history?: AdvisorTurnItem[];
  }): Promise<AdvisorAnswerDto> {
    return rpcBridge.invoke<AdvisorAnswerDto>('advisor.askCodex', params);
  },

  askOpenAi(params: {
    presetName?: string;
    detail?: AdvisorDetailMode;
    focus?: AdvisorFocusMode;
    focusSlot?: string;
    context?: string;
    history?: AdvisorTurnItem[];
    apiKey?: string;
    model?: string;
  }): Promise<AdvisorAnswerDto> {
    return rpcBridge.invoke<AdvisorAnswerDto>('advisor.askOpenAi', params);
  },

  saveManualSections(sections: {
    profile?: string;
    charms?: string;
    skills?: string;
    paragon?: string;
    warPlans?: string;
  }): Promise<AdvisorStateDto> {
    return rpcBridge.invoke<AdvisorStateDto>('advisor.saveManualSections', sections);
  },

  startPageScan(): Promise<AdvisorStateDto> {
    return rpcBridge.invoke<AdvisorStateDto>('advisor.startPageScan');
  },

  stopPageScan(): Promise<AdvisorStateDto> {
    return rpcBridge.invoke<AdvisorStateDto>('advisor.stopPageScan');
  },

  confirmPageDraft(pageIndex: number, text?: string, profile?: string, sourceDraft?: string): Promise<AdvisorStateDto> {
    return rpcBridge.invoke<AdvisorStateDto>('advisor.confirmPageDraft', { pageIndex, text, profile, sourceDraft });
  },

  onScanUpdated(handler: (payload: AdvisorStateDto) => void): () => void {
    return rpcBridge.on<AdvisorStateDto>('advisor.scanUpdated', handler);
  },
};

export const overlayApi = {
  getState(): Promise<OverlayRuntimeStateDto> {
    return rpcBridge.invoke<OverlayRuntimeStateDto>('overlay.getState');
  },

  toggle(): Promise<OverlayRuntimeStateDto> {
    return rpcBridge.invoke<OverlayRuntimeStateDto>('overlay.toggle');
  },

  openToolWindow(target: OverlayToolWindowTarget): Promise<OverlayOpenToolResult> {
    return rpcBridge.invoke<OverlayOpenToolResult>('overlay.openToolWindow', { target });
  },

  recordFeedback(note?: string): Promise<OverlayFeedbackResult> {
    return rpcBridge.invoke<OverlayFeedbackResult>('overlay.recordFeedback', note ? { note } : {});
  },

  onStateChanged(handler: (payload: OverlayRuntimeStateDto) => void): () => void {
    return rpcBridge.on<OverlayRuntimeStateDto>('overlay.stateChanged', handler);
  },
};
