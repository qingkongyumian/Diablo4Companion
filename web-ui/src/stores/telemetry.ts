import { defineStore } from 'pinia';
import { ref } from 'vue';
import { telemetryApi } from '@/api/endpoints';
import type { TelemetrySnapshotDto } from '@/api/types';

export const useTelemetryStore = defineStore('telemetry', () => {
  const loading = ref(false);
  const error = ref<string | null>(null);
  const snapshot = ref<TelemetrySnapshotDto | null>(null);
  const sampleQuery = ref('');

  let unsubUpdated: (() => void) | null = null;
  let tickTimer: ReturnType<typeof setInterval> | null = null;

  async function load(): Promise<void> {
    loading.value = true;
    error.value = null;
    try {
      snapshot.value = await telemetryApi.getSnapshot();
    } catch (err) {
      error.value = err instanceof Error ? err.message : String(err);
    } finally {
      loading.value = false;
    }
  }

  async function farmingControl(action: 'start' | 'pause' | 'lap' | 'finish'): Promise<void> {
    snapshot.value = await telemetryApi.farmingControl(action);
  }

  async function perfControl(action: 'start' | 'stop' | 'reset' | 'sample'): Promise<void> {
    snapshot.value = await telemetryApi.perfControl(action);
  }

  async function recordFeedback(note?: string): Promise<string> {
    const res = await telemetryApi.recordFeedback(note);
    snapshot.value = res.snapshot;
    return res.result.summaryMessage;
  }

  async function openFeedbackFolder(): Promise<void> {
    await telemetryApi.openFeedbackFolder();
  }

  function startListeners(): void {
    if (!unsubUpdated) {
      unsubUpdated = telemetryApi.onUpdated((payload) => {
        snapshot.value = payload;
      });
    }
    if (!tickTimer) {
      tickTimer = setInterval(() => {
        if (snapshot.value?.farming.isRunning) {
          void telemetryApi.getSnapshot().then((s) => {
            snapshot.value = s;
          });
        }
      }, 2000);
    }
  }

  function stopListeners(): void {
    unsubUpdated?.();
    unsubUpdated = null;
    if (tickTimer) {
      clearInterval(tickTimer);
      tickTimer = null;
    }
  }

  return {
    loading,
    error,
    snapshot,
    sampleQuery,
    load,
    farmingControl,
    perfControl,
    recordFeedback,
    openFeedbackFolder,
    startListeners,
    stopListeners,
  };
});
