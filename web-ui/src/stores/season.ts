import { defineStore } from 'pinia';
import { ref } from 'vue';
import { seasonApi } from '@/api/endpoints';
import type { SeasonOverviewDto } from '@/api/types';

export type SeasonTab = 'guide' | 'systems' | 'classes' | 'loot';

export const useSeasonStore = defineStore('season', () => {
  const loading = ref(false);
  const error = ref<string | null>(null);
  const activeTab = ref<SeasonTab>('guide');
  const stageFilter = ref<string>('all');
  const overview = ref<SeasonOverviewDto | null>(null);

  async function load(): Promise<void> {
    loading.value = true;
    error.value = null;
    try {
      overview.value = await seasonApi.getOverview();
    } catch (err) {
      error.value = err instanceof Error ? err.message : String(err);
    } finally {
      loading.value = false;
    }
  }

  async function toggleMilestone(id: string, completed?: boolean): Promise<void> {
    overview.value = await seasonApi.toggleMilestone(id, completed);
  }

  async function setStageOverride(stageKey: string): Promise<void> {
    overview.value = await seasonApi.setStageOverride(stageKey);
  }

  async function setSelectedClass(classId: string): Promise<void> {
    overview.value = await seasonApi.setSelectedClass(classId);
  }

  async function resetProgress(): Promise<void> {
    overview.value = await seasonApi.resetProgress();
  }

  async function toggleLootTarget(key: string, field: 'acquired' | 'pinned', enabled?: boolean): Promise<void> {
    overview.value = await seasonApi.toggleLootTarget(key, field, enabled);
  }

  return {
    loading,
    error,
    activeTab,
    stageFilter,
    overview,
    load,
    toggleMilestone,
    setStageOverride,
    setSelectedClass,
    resetProgress,
    toggleLootTarget,
  };
});
