import { defineStore } from 'pinia';
import { ref } from 'vue';
import { settingsApi } from '@/api/endpoints';
import type { SettingsPayloadDto } from '@/api/types';
import { useAppStore } from './app';

export type SettingsSection = 'general' | 'ocr' | 'overlay' | 'hotkeys' | 'presets';

export const useSettingsStore = defineStore('settings', () => {
  const appStore = useAppStore();

  const loading = ref(false);
  const saving = ref(false);
  const error = ref<string | null>(null);
  const section = ref<SettingsSection>('general');
  const data = ref<SettingsPayloadDto | null>(null);

  async function load(): Promise<void> {
    loading.value = true;
    error.value = null;
    try {
      data.value = await settingsApi.getAll();
    } catch (err) {
      error.value = err instanceof Error ? err.message : String(err);
    } finally {
      loading.value = false;
    }
  }

  async function updatePatch(patch: Record<string, unknown>): Promise<void> {
    saving.value = true;
    try {
      data.value = await settingsApi.update(patch);
      await appStore.loadBootstrap();
    } finally {
      saving.value = false;
    }
  }

  async function setHotkeyRecording(paused: boolean): Promise<void> {
    await settingsApi.setHotkeyRecording(paused);
  }

  async function updateHotkey(params: {
    id: string;
    isEnabled?: boolean;
    key?: string;
    modifiers?: string;
  }): Promise<void> {
    saving.value = true;
    try {
      data.value = await settingsApi.updateHotkey(params);
    } finally {
      saving.value = false;
    }
  }

  async function downloadSystemPreset(fileName: string): Promise<void> {
    await settingsApi.downloadSystemPreset(fileName);
  }

  return {
    loading,
    saving,
    error,
    section,
    data,
    load,
    updatePatch,
    setHotkeyRecording,
    updateHotkey,
    downloadSystemPreset,
  };
});
