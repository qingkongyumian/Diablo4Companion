import { mergeReview } from '@/lib/buildReview';
import { createMockDiagnostics, createMockPresets, createMockStudioContext } from './mockStudioData';
import {
  createMockAffixCatalog,
  createMockEnchantPool,
  createMockHubData,
  createMockPresetRules,
} from './mockPhase2Data';
import {
  createMockBossPartyState,
  createMockCompareState,
  createMockRunewordReport,
  createMockSeasonOverview,
  createMockSettings,
  createMockTelemetrySnapshot,
  createMockTradeList,
  createMockWorldEvents,
} from './mockPhase3Data';
import type {
  AdvisorAnswerDto,
  AdvisorStateDto,
  BootstrapPayload,
  OverlayFeedbackResult,
  OverlayOpenToolResult,
  OverlayRuntimeStateDto,
  PresetRuleEntryDto,
  PresetRulesDto,
  RpcErrorPayload,
  RpcEventMessage,
  RpcRequest,
  RpcResponse,
  WindowControlAction,
  WindowStatePayload,
} from './types';

export interface RpcBridge {
  readonly isNativeHost: boolean;
  invoke<T = unknown>(method: string, params?: Record<string, unknown>): Promise<T>;
  on<T = unknown>(event: string, handler: (payload: T) => void): () => void;
}

export interface WebView2HostLike {
  postMessage(message: unknown): void;
  addEventListener(type: 'message', listener: (event: MessageEvent<unknown>) => void): void;
  removeEventListener(type: 'message', listener: (event: MessageEvent<unknown>) => void): void;
}

export class RpcError extends Error {
  readonly code: string;
  readonly data?: unknown;

  constructor(payload: RpcErrorPayload) {
    super(payload.message);
    this.name = 'RpcError';
    this.code = payload.code;
    this.data = payload.data;
  }
}

interface PendingCall {
  resolve: (value: unknown) => void;
  reject: (reason: unknown) => void;
  timer: ReturnType<typeof setTimeout>;
}

const DEFAULT_TIMEOUT_MS = 15000;

function getNativeWebViewHost(): WebView2HostLike | undefined {
  if (typeof window === 'undefined') return undefined;
  const w = window as unknown as {
    chrome?: {
      webview?: WebView2HostLike;
    };
  };
  return w.chrome?.webview;
}

function parseMessagePayload(raw: unknown): (RpcResponse & Partial<RpcEventMessage>) | null {
  if (raw == null) return null;
  if (typeof raw === 'string') {
    try {
      return JSON.parse(raw) as RpcResponse & Partial<RpcEventMessage>;
    } catch {
      return null;
    }
  }
  if (typeof raw === 'object') {
    return raw as RpcResponse & Partial<RpcEventMessage>;
  }
  return null;
}

export function createWebViewTransport(
  hostOverride?: WebView2HostLike,
  timeoutMs = DEFAULT_TIMEOUT_MS,
): RpcBridge {
  const host = hostOverride ?? getNativeWebViewHost();
  const listeners = new Map<string, Set<(payload: unknown) => void>>();
  let nextId = 1;
  const pending = new Map<number, PendingCall>();

  let mockMaximized = false;
  let mockCapturing = false;
  const mockOverlayState: OverlayRuntimeStateDto = {
    isEnabled: false,
    isScreencaptureLocked: false,
    overlayMarkerMode: 'Show All',
    isQuickHudOpen: false,
    isParagonOverlayOpen: false,
    isLootGuideOpen: false,
  };
  const mockPresets = createMockPresets();
  let mockDiagnostics = createMockDiagnostics();
  const mockAdvisorState: AdvisorStateDto = {
    hasCodex: false,
    hasOpenAi: false,
    openAiModel: '',
    pages: ['护身符', '技能', '巅峰与雕文', '战争计划'],
    isScanningPages: false,
    scanStatus: '尚未扫描 · 点击“扫描游戏四页”后切回游戏依次打开面板',
    pageDrafts: ['', '', '', ''],
    manualSections: mockDiagnostics.manualSections ?? { charms: '', skills: '', paragon: '', warPlans: '' },
  };
  const mockHubData = createMockHubData();
  const mockCatalog = createMockAffixCatalog();
  const mockSeasonOverview = createMockSeasonOverview();
  const mockSettings = createMockSettings();
  const mockTelemetry = createMockTelemetrySnapshot();
  const mockTrade = createMockTradeList();
  const mockWorldEvents = createMockWorldEvents();
  const mockCompare = createMockCompareState();
  const mockBossParty = createMockBossPartyState();
  const mockRunesReport = createMockRunewordReport();

  function cloneData<V>(value: V): V {
    return JSON.parse(JSON.stringify(value)) as V;
  }
  const mockRulesMap = new Map<string, PresetRulesDto>();
  for (const p of mockPresets.presets) {
    mockRulesMap.set(p.name, createMockPresetRules(p.name));
  }

  function getOrCreateMockRules(presetName?: string): PresetRulesDto {
    const key = (presetName || mockPresets.activePresetName || mockPresets.presets[0]?.name || '').trim();
    let rules = mockRulesMap.get(key);
    if (!rules) {
      rules = createMockPresetRules(key);
      mockRulesMap.set(key, rules);
    }
    return rules;
  }

  function cloneRules(rules: PresetRulesDto): PresetRulesDto {
    return {
      presetName: rules.presetName,
      affixes: rules.affixes.map((x) => ({ ...x })),
      aspects: rules.aspects.map((x) => ({ ...x })),
      uniques: rules.uniques.map((x) => ({ ...x })),
      sigils: rules.sigils.map((x) => ({ ...x })),
      runes: rules.runes.map((x) => ({ ...x })),
    };
  }

  function syncMockPresetCounts(presetName: string, rules: PresetRulesDto): void {
    const target = mockPresets.presets.find((p) => p.name === presetName);
    if (!target) return;
    target.affixCount = rules.affixes.length;
    target.aspectCount = rules.aspects.length;
    target.uniqueCount = rules.uniques.length;
    target.sigilCount = rules.sigils.length;
    target.runeCount = rules.runes.length;
  }

  if (host) {
    const onMessage = (event: MessageEvent<unknown>) => {
      const payload = parseMessagePayload(event.data);
      if (!payload) return;

      if (typeof payload.id === 'number') {
        const entry = pending.get(payload.id);
        if (!entry) return;
        pending.delete(payload.id);
        clearTimeout(entry.timer);

        if (payload.error) {
          entry.reject(new RpcError(payload.error));
        } else {
          entry.resolve(payload.result);
        }
        return;
      }

      if (typeof payload.event === 'string' && payload.event.length > 0) {
        const set = listeners.get(payload.event);
        if (!set) return;
        for (const handler of set) {
          handler(payload.data);
        }
      }
    };

    host.addEventListener('message', onMessage);
  }

  function emitLocalEvent(eventName: string, data: unknown): void {
    const set = listeners.get(eventName);
    if (!set) return;
    for (const handler of set) {
      handler(data);
    }
  }

  async function invokeMock<T>(method: string, params?: Record<string, unknown>): Promise<T> {
    if (method === 'app.getBootstrap') {
      const hashRoute =
        typeof window !== 'undefined' && window.location.hash.startsWith('#')
          ? window.location.hash.slice(1) || '/'
          : '/';
      const mockBootstrap: BootstrapPayload = {
        appVersion: '0.0.0-browser',
        appLanguage: 'zh-CN',
        affixLanguage: 'zhCN',
        theme: 'obsidian-dark',
        activePreset: mockPresets.activePresetName,
        presetCount: mockPresets.presets.length,
        isDebugMode: true,
        isWebViewHost: false,
        isMaximized: mockMaximized,
        webViewVersion: 'Browser Mock',
        virtualHosts: {
          app: 'https://app.d4c.local',
          assets: 'https://assets.d4c.local',
          static: 'https://static.d4c.local',
        },
        startRoute: hashRoute,
        timestampUtc: new Date().toISOString(),
      };
      return mockBootstrap as T;
    }

    if (method === 'app.windowControl') {
      const action = params?.action as WindowControlAction | undefined;
      if (action === 'toggleMaximize') {
        mockMaximized = !mockMaximized;
        emitLocalEvent('window.stateChanged', {
          isMaximized: mockMaximized,
          isTopMost: false,
          width: typeof window !== 'undefined' ? window.innerWidth : 1400,
          height: typeof window !== 'undefined' ? window.innerHeight : 860,
        });
      }
      const state: WindowStatePayload = {
        isMaximized: mockMaximized,
        isTopMost: false,
        width: typeof window !== 'undefined' ? window.innerWidth : 1400,
        height: typeof window !== 'undefined' ? window.innerHeight : 860,
      };
      return state as T;
    }

    if (method === 'app.openExternal' || method === 'app.openPath') {
      return { opened: String(params?.url ?? params?.target ?? '') } as T;
    }

    if (method === 'presets.list') {
      return mockPresets as T;
    }

    if (method === 'presets.activate') {
      const name = String(params?.name ?? '');
      mockPresets.activePresetName = name;
      mockPresets.presets.forEach((p) => {
        p.isActive = p.name === name;
      });
      return { activePresetName: name } as T;
    }

    if (method === 'presets.create') {
      const name = String(params?.name ?? '').trim();
      if (!name) {
        throw new RpcError({ code: 'INVALID_PARAMS', message: '方案名称不能为空。' });
      }
      if (mockPresets.presets.some((p) => p.name.toLowerCase() === name.toLowerCase())) {
        throw new RpcError({ code: 'INVALID_PARAMS', message: `已存在同名方案「${name}」。` });
      }
      const copyFrom = typeof params?.copyFrom === 'string' ? params.copyFrom : '';
      const sourceRules = copyFrom ? getOrCreateMockRules(copyFrom) : undefined;
      const newRules: PresetRulesDto = sourceRules
        ? {
            presetName: name,
            affixes: sourceRules.affixes.map((x) => ({ ...x })),
            aspects: sourceRules.aspects.map((x) => ({ ...x })),
            uniques: sourceRules.uniques.map((x) => ({ ...x })),
            sigils: sourceRules.sigils.map((x) => ({ ...x })),
            runes: sourceRules.runes.map((x) => ({ ...x })),
          }
        : { presetName: name, affixes: [], aspects: [], uniques: [], sigils: [], runes: [] };
      mockRulesMap.set(name, newRules);
      mockPresets.activePresetName = name;
      mockPresets.presets.forEach((p) => {
        p.isActive = false;
      });
      mockPresets.presets.unshift({
        name,
        classKey: 'Sorcerer',
        classShortCode: 'SORC',
        className: '巫师',
        sourceSite: '',
        sourceBuildId: '',
        sourceVariantName: '',
        isActive: true,
        affixCount: newRules.affixes.length,
        aspectCount: newRules.aspects.length,
        uniqueCount: newRules.uniques.length,
        sigilCount: newRules.sigils.length,
        runeCount: newRules.runes.length,
        paragonBoardCount: 0,
      });
      return { presetName: name, list: mockPresets } as T;
    }

    if (method === 'presets.rename') {
      const oldName = String(params?.oldName ?? '').trim();
      const newName = String(params?.newName ?? '').trim();
      const target = mockPresets.presets.find((p) => p.name === oldName);
      if (!target || !newName) {
        throw new RpcError({ code: 'INVALID_PARAMS', message: '方案不存在或新名称为空。' });
      }
      const prevRules = mockRulesMap.get(oldName);
      mockRulesMap.delete(oldName);
      if (prevRules) {
        prevRules.presetName = newName;
        mockRulesMap.set(newName, prevRules);
      }
      target.name = newName;
      if (mockPresets.activePresetName === oldName) {
        mockPresets.activePresetName = newName;
      }
      return { oldName, newName, list: mockPresets } as T;
    }

    if (method === 'presets.delete') {
      const name = String(params?.name ?? '');
      const idx = mockPresets.presets.findIndex((p) => p.name === name);
      if (idx < 0) {
        throw new RpcError({ code: 'INVALID_PARAMS', message: `方案「${name}」不存在。` });
      }
      const wasActive = mockPresets.presets[idx].isActive;
      mockPresets.presets.splice(idx, 1);
      mockRulesMap.delete(name);
      if (wasActive && mockPresets.presets.length > 0) {
        mockPresets.presets[0].isActive = true;
        mockPresets.activePresetName = mockPresets.presets[0].name;
      }
      return { deleted: true, activePresetName: mockPresets.activePresetName, list: mockPresets } as T;
    }

    if (method === 'presets.exportCode') {
      const name = String(params?.name ?? mockPresets.activePresetName);
      const rules = getOrCreateMockRules(name);
      const encoded = btoa(unescape(encodeURIComponent(JSON.stringify({ n: name, a: rules.affixes.length }))));
      return { name, code: `D4C1:${encoded}` } as T;
    }

    if (method === 'presets.importCode') {
      const rawCode = String(params?.code ?? '').trim();
      if (!rawCode.startsWith('D4C1:') || rawCode.length < 10) {
        throw new RpcError({ code: 'INVALID_PARAMS', message: '无效分享码：必须以 D4C1: 开头。' });
      }
      const customName = typeof params?.customName === 'string' && params.customName.trim()
        ? params.customName.trim()
        : `分享码导入方案 ${mockPresets.presets.length + 1}`;
      const newRules = createMockPresetRules(customName);
      mockRulesMap.set(customName, newRules);
      mockPresets.activePresetName = customName;
      mockPresets.presets.forEach((p) => {
        p.isActive = false;
      });
      mockPresets.presets.unshift({
        name: customName,
        classKey: 'Sorcerer',
        classShortCode: 'SORC',
        className: '巫师',
        sourceSite: 'ShareCode',
        sourceBuildId: '',
        sourceVariantName: '',
        isActive: true,
        affixCount: newRules.affixes.length,
        aspectCount: newRules.aspects.length,
        uniqueCount: newRules.uniques.length,
        sigilCount: newRules.sigils.length,
        runeCount: newRules.runes.length,
        paragonBoardCount: 0,
      });
      return {
        presetName: customName,
        affixCount: newRules.affixes.length,
        aspectCount: newRules.aspects.length,
        uniqueCount: newRules.uniques.length,
        sigilCount: newRules.sigils.length,
        runeCount: newRules.runes.length,
        list: mockPresets,
      } as T;
    }

    if (method === 'builds.getHubData') {
      return mockHubData as T;
    }

    if (method === 'builds.importCurated') {
      const buildId = String(params?.buildId ?? '');
      const build = mockHubData.curatedBuilds.find((b) => b.id === buildId);
      const name = build?.title ?? `精选构筑 (${buildId})`;
      const newRules: PresetRulesDto = {
        presetName: name,
        affixes: [],
        aspects: (build?.aspects ?? []).map((a) => ({
          id: a.id,
          type: a.slot,
          colorKey: 'orange',
          isGreater: false,
          isTempered: false,
          isImplicit: false,
          isAnyType: false,
        })),
        uniques: (build?.uniques ?? []).map((u) => ({
          id: u.id,
          type: '',
          colorKey: 'purple',
          isGreater: false,
          isTempered: false,
          isImplicit: false,
          isAnyType: false,
        })),
        sigils: [],
        runes: [],
      };
      mockRulesMap.set(name, newRules);
      mockPresets.activePresetName = name;
      mockPresets.presets.forEach((p) => {
        p.isActive = false;
      });
      mockPresets.presets.unshift({
        name,
        classKey: build?.classId ?? 'sorc',
        classShortCode: 'CUR',
        className: build?.className ?? '巫师',
        sourceSite: 'Curated',
        sourceBuildId: buildId,
        sourceVariantName: '',
        isActive: true,
        affixCount: 0,
        aspectCount: newRules.aspects.length,
        uniqueCount: newRules.uniques.length,
        sigilCount: 0,
        runeCount: 0,
        paragonBoardCount: 0,
      });
      return { presetName: name } as T;
    }

    if (method === 'builds.detectUrl') {
      const rawUrl = String(params?.url ?? '').trim();
      const d2cMatch = rawUrl.match(/[?&]bd=([a-zA-Z0-9]{4,})/);
      if (d2cMatch || /^[a-zA-Z0-9]{4,16}$/.test(rawUrl)) {
        const id = d2cMatch?.[1] ?? rawUrl;
        return {
          detected: true,
          source: 'D2Core',
          sourceName: '暗黑核 (D2Core)',
          importTarget: id,
          displayId: id,
          originalUrl: rawUrl,
        } as T;
      }
      if (/maxroll\.gg/i.test(rawUrl)) {
        const id = rawUrl.split('/').filter(Boolean).pop() ?? 'planner';
        return {
          detected: true,
          source: 'Maxroll',
          sourceName: 'Maxroll',
          importTarget: id,
          displayId: id,
          originalUrl: rawUrl,
        } as T;
      }
      return {
        detected: false,
        source: '',
        sourceName: '',
        importTarget: '',
        displayId: '',
        originalUrl: rawUrl,
      } as T;
    }

    if (method === 'builds.downloadByUrl') {
      const url = String(params?.url ?? '').trim();
      const detected = await invokeMock<{ detected: boolean; source: string; sourceName: string; importTarget: string; displayId: string }>('builds.detectUrl', { url });
      if (!detected.detected) {
        throw new RpcError({ code: 'INVALID_PARAMS', message: '未能识别该链接。' });
      }
      return {
        imported: true,
        source: detected.source,
        sourceName: detected.sourceName,
        importTarget: detected.importTarget,
        displayId: detected.displayId,
      } as T;
    }

    if (method === 'builds.createPresetFromLocalBuild') {
      const variantName = String(params?.variantName ?? '默认分支');
      const buildId = String(params?.buildId ?? '');
      const build = mockHubData.localBuilds.find((b) => b.id === buildId);
      const name = String(params?.presetName || `${build?.name ?? buildId} - ${variantName}`);
      mockPresets.activePresetName = name;
      return { presetName: name } as T;
    }

    if (method === 'builds.removeLocalBuild') {
      const buildId = String(params?.buildId ?? '');
      mockHubData.localBuilds = mockHubData.localBuilds.filter((b) => b.id !== buildId);
      return { removed: true } as T;
    }

    if (method === 'builds.syncRemoteData') {
      return {
        success: true,
        anyFileUpdated: false,
        curatedVersion: mockHubData.dataVersion,
        message: `当前已是最新赛季数据（${mockHubData.dataVersion}）`,
      } as T;
    }

    if (method === 'builds.openCommunityBrowser') {
      return { opened: true, url: String(params?.url ?? '') } as T;
    }

    if (method === 'affixes.getCatalog') {
      return mockCatalog as T;
    }

    if (method === 'affixes.getPresetRules') {
      return cloneRules(getOrCreateMockRules(typeof params?.presetName === 'string' ? params.presetName : undefined)) as T;
    }

    if (method === 'affixes.toggleSlotMatrix') {
      const rules = getOrCreateMockRules(typeof params?.presetName === 'string' ? params.presetName : undefined);
      const category = String(params?.category ?? 'affix');
      const id = String(params?.id ?? '');
      const type = String(params?.type ?? '').toLowerCase();
      const enabled = Boolean(params?.enabled ?? true);
      const isGreater = Boolean(params?.isGreater ?? false);
      const isTempered = Boolean(params?.isTempered ?? false);
      const isImplicit = Boolean(params?.isImplicit ?? false);
      const isAnyType = Boolean(params?.isAnyType ?? false);
      const colorKey = String(params?.colorKey ?? 'green');

      const listMap: Record<string, PresetRuleEntryDto[]> = {
        affix: rules.affixes,
        aspect: rules.aspects,
        unique: rules.uniques,
        sigil: rules.sigils,
        rune: rules.runes,
      };
      const list = listMap[category];
      if (!list) throw new RpcError({ code: 'INVALID_PARAMS', message: 'Invalid category' });

      const matchFn = (entry: PresetRuleEntryDto) => {
        if (entry.id !== id) return false;
        if (category === 'affix') {
          return entry.type === type && entry.isGreater === isGreater && entry.isTempered === isTempered && entry.isImplicit === isImplicit;
        }
        if (category === 'aspect') return entry.type === type;
        return true;
      };

      if (enabled) {
        if (!list.some(matchFn)) {
          list.push({ id, type, colorKey, isGreater, isTempered, isImplicit, isAnyType });
        }
      } else {
        for (let i = list.length - 1; i >= 0; i--) {
          if (matchFn(list[i])) list.splice(i, 1);
        }
      }

      syncMockPresetCounts(rules.presetName, rules);
      return cloneRules(rules) as T;
    }

    if (method === 'affixes.updateRuleColor') {
      const rules = getOrCreateMockRules(typeof params?.presetName === 'string' ? params.presetName : undefined);
      const category = String(params?.category ?? 'affix');
      const id = String(params?.id ?? '');
      const type = String(params?.type ?? '').toLowerCase();
      const colorKey = String(params?.colorKey ?? 'green');
      const list = category === 'affix' ? rules.affixes
        : category === 'aspect' ? rules.aspects
          : category === 'unique' ? rules.uniques
            : category === 'sigil' ? rules.sigils
              : rules.runes;
      list.forEach((entry) => {
        if (entry.id === id && (!type || entry.type === type)) {
          entry.colorKey = colorKey;
        }
      });
      return cloneRules(rules) as T;
    }

    if (method === 'affixes.setRuleFlags') {
      const rules = getOrCreateMockRules(typeof params?.presetName === 'string' ? params.presetName : undefined);
      const id = String(params?.id ?? '');
      const type = String(params?.type ?? '').toLowerCase();
      rules.affixes.forEach((entry) => {
        if (entry.id === id && (!type || entry.type === type)) {
          if (typeof params?.isGreater === 'boolean') entry.isGreater = params.isGreater;
          if (typeof params?.isTempered === 'boolean') entry.isTempered = params.isTempered;
          if (typeof params?.isImplicit === 'boolean') entry.isImplicit = params.isImplicit;
          if (typeof params?.isAnyType === 'boolean') entry.isAnyType = params.isAnyType;
        }
      });
      return cloneRules(rules) as T;
    }

    if (method === 'affixes.setMinimalValue') {
      const id = String(params?.id ?? '');
      const minimalValue = Number(params?.minimalValue ?? 0);
      const item = mockCatalog.affixes.find((a) => a.id === id);
      if (item) item.minimalValue = minimalValue;
      return { id, minimalValue } as T;
    }

    if (method === 'affixes.setSigilTier') {
      const id = String(params?.id ?? '');
      const tier = String(params?.tier ?? 'F');
      const sigil = mockCatalog.sigils.find((s) => s.id === id);
      if (sigil) sigil.tier = tier;
      return { id, tier } as T;
    }

    if (method === 'affixes.getEnchantPool') {
      return createMockEnchantPool(
        String(params?.slotKey ?? 'ring'),
        typeof params?.classIndex === 'number' ? params.classIndex : -1,
        String(params?.query ?? ''),
      ) as T;
    }

    if (method === 'builds.getStudioContext') {
      const variantName = typeof params?.variantName === 'string' && params.variantName
        ? params.variantName
        : '暴风雪日常终局';
      return createMockStudioContext(variantName) as T;
    }

    if (method === 'builds.switchVariant') {
      const variantName = String(params?.variantName ?? '暴风雪日常终局');
      return createMockStudioContext(variantName) as T;
    }

    if (method === 'builds.saveWarPlanProgress') {
      return {
        ok: true,
        treeKey: String(params?.treeKey ?? ''),
        count: Array.isArray(params?.history) ? params.history.length : 0,
      } as T;
    }

    if (method === 'snapshot.listProfiles') {
      return { activeProfile: mockDiagnostics.activeProfile, profiles: mockDiagnostics.profiles } as T;
    }

    if (method === 'snapshot.getDiagnostics') {
      return mockDiagnostics as T;
    }

    if (method === 'snapshot.toggleCapture') {
      mockCapturing = typeof params?.enabled === 'boolean' ? params.enabled : !mockCapturing;
      mockDiagnostics.isCapturing = mockCapturing;
      emitLocalEvent('snapshot.captureStateChanged', { isCapturing: mockCapturing });
      return { isCapturing: mockCapturing } as T;
    }

    if (method === 'snapshot.createProfile') {
      const name = String(params?.name ?? '新角色');
      if (!mockDiagnostics.profiles.includes(name)) {
        mockDiagnostics.profiles = [...mockDiagnostics.profiles, name];
      }
      mockDiagnostics.activeProfile = name;
      return mockDiagnostics as T;
    }

    if (method === 'snapshot.switchProfile') {
      mockDiagnostics.activeProfile = String(params?.name ?? '默认角色');
      return mockDiagnostics as T;
    }

    if (method === 'snapshot.deleteProfile') {
      const name = String(params?.name ?? '');
      mockDiagnostics.profiles = mockDiagnostics.profiles.filter((p) => p !== name);
      mockDiagnostics.activeProfile = mockDiagnostics.profiles[0] ?? '默认角色';
      return { deleted: true, diagnostics: mockDiagnostics } as T;
    }

    if (
      method === 'snapshot.toggleLock' ||
      method === 'snapshot.updateAffixValue' ||
      method === 'snapshot.swapRings' ||
      method === 'snapshot.removeSlot'
    ) {
      emitLocalEvent('snapshot.slotUpdated', {
        slotKey: String(params?.slotKey ?? ''),
        capturedCount: mockDiagnostics.report.capturedSlotCount,
        timestampUtc: new Date().toISOString(),
      });
      return mockDiagnostics as T;
    }

    if (method === 'snapshot.clear') {
      mockDiagnostics = {
        ...mockDiagnostics,
        report: {
          ...mockDiagnostics.report,
          capturedSlotCount: 0,
          overallReadinessPercent: 0,
        },
      };
      return mockDiagnostics as T;
    }

    // Phase 3 mocks
    if (method === 'season.getOverview') {
      return cloneData(mockSeasonOverview) as T;
    }

    if (method === 'season.toggleMilestone') {
      const id = String(params?.id ?? '');
      const target = mockSeasonOverview.milestones.find((m) => m.id === id);
      if (target) {
        target.completed = typeof params?.completed === 'boolean' ? params.completed : !target.completed;
      }
      const done = mockSeasonOverview.milestones.filter((m) => m.completed).length;
      const total = mockSeasonOverview.milestones.length;
      mockSeasonOverview.recommendation.completedCount = done;
      mockSeasonOverview.recommendation.totalCount = total;
      mockSeasonOverview.recommendation.completionPercent = total > 0 ? Math.round((done * 100) / total) : 0;
      return cloneData(mockSeasonOverview) as T;
    }

    if (method === 'season.setStageOverride') {
      mockSeasonOverview.selectedStageOverride = String(params?.stageKey ?? 'auto');
      return cloneData(mockSeasonOverview) as T;
    }

    if (method === 'season.setSelectedClass') {
      mockSeasonOverview.selectedClassId = String(params?.classId ?? 'sorc');
      return cloneData(mockSeasonOverview) as T;
    }

    if (method === 'season.resetProgress') {
      mockSeasonOverview.selectedStageOverride = 'auto';
      mockSeasonOverview.milestones.forEach((m) => {
        m.completed = false;
      });
      mockSeasonOverview.recommendation.completedCount = 0;
      mockSeasonOverview.recommendation.completionPercent = 0;
      return cloneData(mockSeasonOverview) as T;
    }

    if (method === 'season.toggleLootTarget') {
      const key = String(params?.key ?? '');
      const field = params?.field === 'pinned' ? 'pinned' : 'acquired';
      const item = mockSeasonOverview.lootChecklist.find((x) => x.key === key);
      if (item) {
        item[field] = typeof params?.enabled === 'boolean' ? params.enabled : !item[field];
      }
      return cloneData(mockSeasonOverview) as T;
    }

    if (method === 'settings.getAll') {
      return cloneData(mockSettings) as T;
    }

    if (method === 'settings.update') {
      const patch = (params?.patch ?? params ?? {}) as Record<string, unknown>;
      Object.entries(patch).forEach(([k, v]) => {
        if (k in mockSettings.general) (mockSettings.general as Record<string, unknown>)[k] = v;
        if (k in mockSettings.ocr) (mockSettings.ocr as Record<string, unknown>)[k] = v;
        if (k in mockSettings.overlay) (mockSettings.overlay as Record<string, unknown>)[k] = v;
      });
      return cloneData(mockSettings) as T;
    }

    if (method === 'settings.setHotkeyRecording') {
      return { paused: Boolean(params?.paused) } as T;
    }

    if (method === 'settings.updateHotkey') {
      const id = String(params?.id ?? '');
      const target = mockSettings.hotkeys.find((h) => h.id === id);
      if (target) {
        if (typeof params?.isEnabled === 'boolean') target.isEnabled = params.isEnabled;
        if (typeof params?.key === 'string') target.key = params.key;
        if (typeof params?.modifiers === 'string') target.modifiers = params.modifiers;
        target.display = `${target.modifiers ? `${target.modifiers.replace(',', ' +')} + ` : ''}${target.key}`;
      }
      return cloneData(mockSettings) as T;
    }

    if (method === 'settings.downloadSystemPreset') {
      return { started: true, fileName: String(params?.fileName ?? '') } as T;
    }

    if (method === 'telemetry.getSnapshot') {
      return cloneData(mockTelemetry) as T;
    }

    if (method === 'telemetry.farmingControl') {
      const action = String(params?.action ?? '');
      if (action === 'start') mockTelemetry.farming.isRunning = true;
      if (action === 'pause') mockTelemetry.farming.isRunning = false;
      if (action === 'lap') {
        mockTelemetry.farming.isRunning = true;
        mockTelemetry.farming.lapCount += 1;
      }
      if (action === 'finish') {
        mockTelemetry.farming.history.unshift({
          startedAt: new Date(Date.now() - 600_000).toISOString(),
          endedAt: new Date().toISOString(),
          durationSeconds: mockTelemetry.farming.elapsedSeconds || 60,
          lapCount: mockTelemetry.farming.lapCount,
          inspectedItems: mockTelemetry.farming.inspectedItems,
          keeperItems: mockTelemetry.farming.keeperItems,
          uniqueItems: mockTelemetry.farming.uniqueItems,
          junkItems: mockTelemetry.farming.junkItems,
          presetName: mockPresets.activePresetName,
        });
        mockTelemetry.farming.isRunning = false;
        mockTelemetry.farming.lapCount = 0;
      }
      return cloneData(mockTelemetry) as T;
    }

    if (method === 'telemetry.perfControl') {
      const action = String(params?.action ?? '');
      if (action === 'start') mockTelemetry.performance.isRecording = true;
      if (action === 'stop') mockTelemetry.performance.isRecording = false;
      if (action === 'sample') {
        mockTelemetry.performance.sampleCount += 1;
        mockTelemetry.performance.recentCpuSamples.push(2.0);
        mockTelemetry.performance.recentOcrLatencies.push(29);
      }
      if (action === 'reset') {
        mockTelemetry.performance.sampleCount = 0;
        mockTelemetry.performance.recentCpuSamples = [];
      }
      return cloneData(mockTelemetry) as T;
    }

    if (method === 'telemetry.recordFeedback') {
      mockTelemetry.feedbackCount += 1;
      mockTelemetry.recentFeedbackSamples.unshift({
        folderName: `${Date.now()}_ring`,
        path: `D:\\Diablo4Companion\\Logging\\OcrFeedback\\${Date.now()}_ring`,
        note: String(params?.note ?? ''),
        itemType: 'ring',
        itemPower: 800,
        ocrEngine: mockTelemetry.ocrEngine,
        affixCount: 4,
        hasScreenshot: true,
      });
      return {
        result: {
          success: true,
          totalRecordedCount: mockTelemetry.feedbackCount,
          bundleDirectory: mockTelemetry.recentFeedbackSamples[0].path,
          summaryMessage: '已采集误识样本快照',
        },
        snapshot: cloneData(mockTelemetry),
      } as T;
    }

    if (method === 'telemetry.openFeedbackFolder') {
      return { opened: true, path: mockTelemetry.feedbackRootDir } as T;
    }

    if (method === 'trade.list') {
      return cloneData(mockTrade) as T;
    }

    if (method === 'trade.add') {
      const itemType = String(params?.itemType ?? 'ring');
      const slot = mockTrade.slots.find((s) => s.key === itemType);
      const rawAffixes = Array.isArray(params?.affixes) ? (params.affixes as { id: string; isGreater: boolean }[]) : [];
      mockTrade.items.push({
        index: mockTrade.items.length,
        itemType,
        itemTypeName: slot?.label ?? itemType,
        value: String(params?.value ?? '高价值关注'),
        affixes: rawAffixes.map((a) => ({
          id: a.id,
          description: mockCatalog.affixes.find((c) => c.id === a.id)?.description ?? a.id,
          isGreater: Boolean(a.isGreater),
        })),
      });
      return cloneData(mockTrade) as T;
    }

    if (method === 'trade.update') {
      const index = Number(params?.index ?? -1);
      const target = mockTrade.items[index];
      if (target) {
        if (typeof params?.itemType === 'string') {
          target.itemType = params.itemType;
          target.itemTypeName = mockTrade.slots.find((s) => s.key === params.itemType)?.label ?? params.itemType;
        }
        if (typeof params?.value === 'string') target.value = params.value;
        if (Array.isArray(params?.affixes)) {
          target.affixes = (params.affixes as { id: string; isGreater: boolean }[]).map((a) => ({
            id: a.id,
            description: mockCatalog.affixes.find((c) => c.id === a.id)?.description ?? a.id,
            isGreater: Boolean(a.isGreater),
          }));
        }
      }
      return cloneData(mockTrade) as T;
    }

    if (method === 'trade.delete') {
      const index = Number(params?.index ?? -1);
      if (index >= 0 && index < mockTrade.items.length) {
        mockTrade.items.splice(index, 1);
        mockTrade.items.forEach((item, idx) => {
          item.index = idx;
        });
      }
      return cloneData(mockTrade) as T;
    }

    if (method === 'trade.setOverlayEnabled') {
      mockTrade.enabled = Boolean(params?.enabled);
      mockSettings.overlay.isTradeOverlayEnabled = mockTrade.enabled;
      return cloneData(mockTrade) as T;
    }

    if (method === 'events.getWorldEvents') {
      return cloneData(mockWorldEvents) as T;
    }

    if (method === 'tools.compare.getState') {
      return cloneData(mockCompare) as T;
    }

    if (method === 'tools.compare.control') {
      const action = String(params?.action ?? 'idle');
      if (action === 'swap') {
        const tmp = mockCompare.slotA;
        mockCompare.slotA = mockCompare.slotB;
        mockCompare.slotB = tmp;
      } else if (action === 'clear') {
        mockCompare.slotA = null;
        mockCompare.slotB = null;
      } else if (action === 'auto') {
        mockCompare.captureMode = 'AutoAlternate';
      } else if (action === 'captureA') {
        mockCompare.captureMode = 'CaptureA';
      } else if (action === 'captureB') {
        mockCompare.captureMode = 'CaptureB';
      } else {
        mockCompare.captureMode = 'Idle';
      }
      return cloneData(mockCompare) as T;
    }

    if (method === 'tools.bossParty.getState') {
      return cloneData(mockBossParty) as T;
    }

    if (method === 'tools.bossParty.action') {
      const action = String(params?.action ?? '');
      if (action === 'setBoss' && typeof params?.bossName === 'string') {
        mockBossParty.state.bossName = params.bossName;
      } else if (action === 'recordTurn') {
        const idx = mockBossParty.state.currentTurnIndex;
        const m = mockBossParty.state.members[idx];
        if (m) {
          m.summonsPaid += 1;
          if (m.remainingSets > 0) m.remainingSets -= 1;
          mockBossParty.state.totalRuns += 1;
          mockBossParty.state.currentTurnIndex = (idx + 1) % mockBossParty.state.members.length;
        }
      } else if (action === 'mythic') {
        mockBossParty.state.mythicDrops = Math.max(0, mockBossParty.state.mythicDrops + Number(params?.delta ?? 1));
      } else if (action === 'undo' && mockBossParty.state.totalRuns > 0) {
        mockBossParty.state.totalRuns -= 1;
      } else if (action === 'reset') {
        mockBossParty.state.totalRuns = 0;
        mockBossParty.state.mythicDrops = 0;
        mockBossParty.state.currentTurnIndex = 0;
      }
      return cloneData(mockBossParty) as T;
    }

    if (method === 'tools.runes.getReport') {
      return cloneData(mockRunesReport) as T;
    }

    if (method === 'tools.runes.setOwnedCount') {
      const runeId = String(params?.runeId ?? '');
      const count = Math.max(0, Number(params?.count ?? 0));
      const entry = mockRunesReport.entries.find((e) => e.runeId === runeId);
      if (entry) entry.ownedCount = count;
      return cloneData(mockRunesReport) as T;
    }

    if (method === 'advisor.getState') {
      return cloneData(mockAdvisorState) as T;
    }

    if (method === 'advisor.generatePrompt' || method === 'advisor.copyPrompt') {
      const preset = String(params?.presetName || mockPresets.activePresetName);
      const ctx = String(params?.context || '').trim();
      const detail = String(params?.detail || 'Comparison');
      const focus = String(params?.focus || 'FullBuild');
      const prompt = [
        `用简体中文回答暗黑 IV 玩家 · 信息范围：${detail} · 聚焦：${focus}`,
        `角色档案：${mockDiagnostics.activeProfile}`,
        `目标配装：${preset}`,
        `实机装备成型度：${mockDiagnostics.report.overallReadinessPercent}%（${mockDiagnostics.report.capturedSlotCount}/${mockDiagnostics.report.activeSlotCount}）`,
        `游戏提取护身符：${mockAdvisorState.manualSections.charms || '未知'}`,
        `游戏提取技能：${mockAdvisorState.manualSections.skills || '未知'}`,
        `游戏提取巅峰：${mockAdvisorState.manualSections.paragon || '未知'}`,
        ctx ? `玩家补充：${ctx}` : '',
      ]
        .filter(Boolean)
        .join('\n');
      return {
        copied: method === 'advisor.copyPrompt',
        charCount: prompt.length,
        prompt,
        textReport: mockDiagnostics.textReport ?? '',
      } as T;
    }

    if (method === 'advisor.copyGapReport') {
      return {
        copied: true,
        text: mockDiagnostics.textReport ?? '',
      } as T;
    }

    if (method === 'advisor.openChatGpt') {
      return { copied: true, desktop: false, charCount: 420 } as T;
    }

    if (method === 'advisor.askCodex' || method === 'advisor.askOpenAi') {
      const res: AdvisorAnswerDto = {
        text: '1. 优先替换护符并保留 2/3 词缀头盔。\n2. 在秘术师先洗头盔「每秒生命恢复 -> 生命上限」(9.1%)。\n3. 门票充足时优先刷格里戈利补全流电石青。',
        sources: [{ title: '暗黑核 S16 攻略站', url: 'https://www.d2core.com/d4/' }],
      };
      return res as T;
    }

    if (method === 'advisor.saveManualSections') {
      mockAdvisorState.manualSections = {
        charms: String(params?.charms ?? mockAdvisorState.manualSections.charms),
        skills: String(params?.skills ?? mockAdvisorState.manualSections.skills),
        paragon: String(params?.paragon ?? mockAdvisorState.manualSections.paragon),
        warPlans: String(params?.warPlans ?? mockAdvisorState.manualSections.warPlans),
      };
      mockDiagnostics.manualSections = cloneData(mockAdvisorState.manualSections);
      return cloneData(mockAdvisorState) as T;
    }

    if (method === 'advisor.startPageScan') {
      mockAdvisorState.isScanningPages = true;
      mockAdvisorState.scanStatus = '正在监听游戏前台窗口（60秒内）';
      return cloneData(mockAdvisorState) as T;
    }

    if (method === 'advisor.stopPageScan') {
      mockAdvisorState.isScanningPages = false;
      mockAdvisorState.scanStatus = '已停止扫描';
      return cloneData(mockAdvisorState) as T;
    }

    if (method === 'advisor.confirmPageDraft') {
      const idx = Number(params?.pageIndex ?? 0);
      const text = String(params?.text ?? mockAdvisorState.pageDrafts[idx] ?? '');
      const key = (['charms', 'skills', 'paragon', 'warPlans'] as const)[idx];
      if (!key || !text.trim()) throw new RpcError({ code: 'INVALID_PARAMS', message: '草稿为空' });
      const { merged } = mergeReview(mockAdvisorState.manualSections[key], text);
      if (merged.length > 4000) throw new RpcError({ code: 'INVALID_PARAMS', message: '超过 4000 字' });
      mockAdvisorState.manualSections[key] = merged;
      mockAdvisorState.pageDrafts[idx] = '';
      mockDiagnostics.manualSections = cloneData(mockAdvisorState.manualSections);
      return cloneData(mockAdvisorState) as T;
    }

    if (method === 'overlay.getState') {
      return { ...mockOverlayState } as T;
    }

    if (method === 'overlay.toggle') {
      mockOverlayState.isEnabled = !mockOverlayState.isEnabled;
      emitLocalEvent('overlay.stateChanged', { ...mockOverlayState });
      return { ...mockOverlayState } as T;
    }

    if (method === 'overlay.openToolWindow') {
      const target = String(params?.target ?? '');
      const normalized = target.toLowerCase();
      if (normalized === 'quickhud') mockOverlayState.isQuickHudOpen = !mockOverlayState.isQuickHudOpen;
      else if (normalized === 'paragonoverlay') mockOverlayState.isParagonOverlayOpen = true;
      else if (normalized === 'lootguide' || normalized === 'lootchecklist') mockOverlayState.isLootGuideOpen = true;
      emitLocalEvent('overlay.stateChanged', { ...mockOverlayState });
      const res: OverlayOpenToolResult = { opened: target, state: { ...mockOverlayState } };
      return res as T;
    }

    if (method === 'overlay.recordFeedback') {
      const res: OverlayFeedbackResult = {
        success: true,
        summary: '已记录当前样本（模拟）',
        sampleFolder: 'Logging/OcrFeedback/mock_sample',
      };
      return res as T;
    }

    throw new RpcError({
      code: 'METHOD_NOT_FOUND',
      message: `Mock transport does not implement "${method}"`,
    });
  }

  return {
    isNativeHost: Boolean(host),

    invoke<T = unknown>(method: string, params?: Record<string, unknown>): Promise<T> {
      if (!host) {
        return invokeMock<T>(method, params);
      }

      const id = nextId++;
      const request: RpcRequest = params ? { id, method, params } : { id, method };

      return new Promise<T>((resolve, reject) => {
        const requestTimeout = ['builds.downloadByUrl', 'builds.refreshCommunityBuild'].includes(method) ? 100000 : timeoutMs;
        const timer = setTimeout(() => {
          pending.delete(id);
          reject(
            new RpcError({
              code: 'RPC_TIMEOUT',
              message: `RPC request "${method}" timed out after ${requestTimeout}ms`,
            }),
          );
        }, requestTimeout);

        pending.set(id, {
          resolve: resolve as (value: unknown) => void,
          reject,
          timer,
        });

        try {
          host.postMessage(request);
        } catch (err) {
          pending.delete(id);
          clearTimeout(timer);
          reject(
            new RpcError({
              code: 'POST_FAILED',
              message: err instanceof Error ? err.message : String(err),
            }),
          );
        }
      });
    },

    on<T = unknown>(event: string, handler: (payload: T) => void): () => void {
      let set = listeners.get(event);
      if (!set) {
        set = new Set();
        listeners.set(event, set);
      }
      const wrapped = handler as (payload: unknown) => void;
      set.add(wrapped);

      return () => {
        const current = listeners.get(event);
        if (!current) return;
        current.delete(wrapped);
        if (current.size === 0) {
          listeners.delete(event);
        }
      };
    },
  };
}

export const rpcBridge: RpcBridge = createWebViewTransport();
