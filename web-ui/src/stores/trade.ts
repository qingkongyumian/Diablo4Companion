import { defineStore } from 'pinia';
import { computed, ref } from 'vue';
import { affixesApi, tradeApi } from '@/api/endpoints';
import type { CatalogAffixDto, TradeListPayloadDto } from '@/api/types';

export const useTradeStore = defineStore('trade', () => {
  const loading = ref(false);
  const saving = ref(false);
  const error = ref<string | null>(null);
  const data = ref<TradeListPayloadDto | null>(null);
  const affixOptions = ref<CatalogAffixDto[]>([]);

  const searchQuery = ref('');
  const slotFilter = ref('');

  const filteredItems = computed(() => {
    const list = data.value?.items ?? [];
    const q = searchQuery.value.trim().toLowerCase();
    const slot = slotFilter.value;

    return list.filter((item) => {
      if (slot && item.itemType !== slot) return false;
      if (!q) return true;
      const hay = [
        item.itemTypeName,
        item.value,
        ...item.affixes.map((a) => `${a.description} ${a.id}`),
      ]
        .join(' ')
        .toLowerCase();
      return hay.includes(q);
    });
  });

  async function load(): Promise<void> {
    loading.value = true;
    error.value = null;
    try {
      const [tradeList, cat] = await Promise.all([
        tradeApi.list(),
        affixOptions.value.length > 0 ? Promise.resolve(null) : affixesApi.getCatalog(),
      ]);
      data.value = tradeList;
      if (cat) affixOptions.value = cat.affixes;
    } catch (err) {
      error.value = err instanceof Error ? err.message : String(err);
    } finally {
      loading.value = false;
    }
  }

  async function addItem(params: {
    itemType: string;
    value: string;
    affixes: { id: string; isGreater: boolean }[];
  }): Promise<void> {
    saving.value = true;
    try {
      data.value = await tradeApi.add(params);
    } finally {
      saving.value = false;
    }
  }

  async function updateItem(params: {
    index: number;
    itemType?: string;
    value?: string;
    affixes?: { id: string; isGreater: boolean }[];
  }): Promise<void> {
    saving.value = true;
    try {
      data.value = await tradeApi.update(params);
    } finally {
      saving.value = false;
    }
  }

  async function deleteItem(index: number): Promise<void> {
    saving.value = true;
    try {
      data.value = await tradeApi.remove(index);
    } finally {
      saving.value = false;
    }
  }

  async function setOverlayEnabled(enabled: boolean): Promise<void> {
    data.value = await tradeApi.setOverlayEnabled(enabled);
  }

  return {
    loading,
    saving,
    error,
    data,
    affixOptions,
    searchQuery,
    slotFilter,
    filteredItems,
    load,
    addItem,
    updateItem,
    deleteItem,
    setOverlayEnabled,
  };
});
