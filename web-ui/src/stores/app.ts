import { defineStore } from 'pinia';
import { ref } from 'vue';
import { appApi, overlayApi } from '@/api/endpoints';
import { rpcBridge } from '@/api/transport';
import type {
  BootstrapPayload,
  OverlayRuntimeStateDto,
  OverlayToolWindowTarget,
  WindowControlAction,
  WindowStatePayload,
} from '@/api/types';

export interface HostEventRecord {
  id: number;
  event: string;
  timestamp: string;
  summary: string;
}

export const useAppStore = defineStore('app', () => {
  const bootstrap = ref<BootstrapPayload | null>(null);
  const loading = ref(false);
  const error = ref<string | null>(null);
  const lastLatencyMs = ref<number | null>(null);
  const isMaximized = ref(false);
  const navCollapsed = ref(false);
  const overlayState = ref<OverlayRuntimeStateDto | null>(null);
  const recentEvents = ref<HostEventRecord[]>([]);

  let listenersInitialized = false;
  let unbindWindowState: (() => void) | null = null;
  let unbindOverlayState: (() => void) | null = null;
  let unbindUpdateAvailable: (() => void) | null = null;
  let eventSeq = 1;

  function pushEvent(event: string, summary: string) {
    recentEvents.value = [
      {
        id: eventSeq++,
        event,
        timestamp: new Date().toLocaleTimeString('zh-CN', { hour12: false }),
        summary,
      },
      ...recentEvents.value.slice(0, 14),
    ];
  }

  async function loadBootstrap(): Promise<BootstrapPayload | null> {
    loading.value = true;
    error.value = null;
    const started = performance.now();
    try {
      const result = await appApi.getBootstrap();
      const elapsed = Math.max(0.1, Number((performance.now() - started).toFixed(1)));
      bootstrap.value = result;
      isMaximized.value = result.isMaximized;
      lastLatencyMs.value = elapsed;
      pushEvent(
        'app.getBootstrap',
        `${result.isWebViewHost ? 'WebView2' : 'Mock'} · v${result.appVersion} · ${elapsed}ms`,
      );
      void loadOverlayState();
      return result;
    } catch (err) {
      error.value = err instanceof Error ? err.message : String(err);
      pushEvent('app.getBootstrap:error', error.value);
      return null;
    } finally {
      loading.value = false;
    }
  }

  async function windowControl(action: WindowControlAction): Promise<WindowStatePayload | null> {
    try {
      const state = await appApi.windowControl(action);
      isMaximized.value = state.isMaximized;
      pushEvent('app.windowControl', `${action} -> max=${state.isMaximized}`);
      return state;
    } catch (err) {
      error.value = err instanceof Error ? err.message : String(err);
      return null;
    }
  }

  function toggleNavCollapsed() {
    navCollapsed.value = !navCollapsed.value;
  }

  function setNavCollapsed(collapsed: boolean) {
    navCollapsed.value = collapsed;
  }

  async function loadOverlayState(): Promise<OverlayRuntimeStateDto | null> {
    try {
      const state = await overlayApi.getState();
      overlayState.value = state;
      return state;
    } catch {
      return null;
    }
  }

  async function toggleOverlay(): Promise<OverlayRuntimeStateDto | null> {
    try {
      const state = await overlayApi.toggle();
      overlayState.value = state;
      pushEvent('overlay.toggle', state.isEnabled ? '游戏内识别已开启' : '游戏内识别已暂停');
      return state;
    } catch (err) {
      error.value = err instanceof Error ? err.message : String(err);
      return null;
    }
  }

  async function openOverlayToolWindow(target: OverlayToolWindowTarget) {
    const res = await overlayApi.openToolWindow(target);
    overlayState.value = res.state;
    return res;
  }

  async function recordOverlayFeedback(note?: string) {
    return overlayApi.recordFeedback(note);
  }

  function initHostListeners() {
    if (listenersInitialized) return;
    listenersInitialized = true;
    unbindWindowState = appApi.onWindowStateChanged((state) => {
      isMaximized.value = state.isMaximized;
      pushEvent('window.stateChanged', `max=${state.isMaximized}, ${state.width}×${state.height}`);
    });
    unbindOverlayState = overlayApi.onStateChanged((state) => {
      overlayState.value = state;
    });
    unbindUpdateAvailable = appApi.onUpdateAvailable((info) => {
      if (bootstrap.value) {
        bootstrap.value = { ...bootstrap.value, updateInfo: info };
      }
      if (info.available) {
        pushEvent('app.updateAvailable', `发现新版本 ${info.latestTag}`);
      }
    });
  }

  function disposeHostListeners() {
    unbindWindowState?.();
    unbindWindowState = null;
    unbindOverlayState?.();
    unbindOverlayState = null;
    unbindUpdateAvailable?.();
    unbindUpdateAvailable = null;
    listenersInitialized = false;
  }

  return {
    isNativeHost: rpcBridge.isNativeHost,
    bootstrap,
    loading,
    error,
    lastLatencyMs,
    isMaximized,
    navCollapsed,
    overlayState,
    recentEvents,
    loadBootstrap,
    loadOverlayState,
    toggleOverlay,
    openOverlayToolWindow,
    recordOverlayFeedback,
    windowControl,
    toggleNavCollapsed,
    setNavCollapsed,
    initHostListeners,
    disposeHostListeners,
  };
});
