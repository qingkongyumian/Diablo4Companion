import { defineStore } from 'pinia';
import { computed, ref } from 'vue';
import { affixesApi, presetsApi } from '@/api/endpoints';
import type {
  AffixCatalogDto,
  CatalogAffixDto,
  CatalogAspectDto,
  CatalogRuneDto,
  CatalogSigilDto,
  CatalogUniqueDto,
  EnchantPoolResultDto,
  PresetRuleEntryDto,
  PresetRulesDto,
  PresetSummary,
  WorkbenchCategory,
} from '@/api/types';
import type { RuleColorKey } from '@/lib/ruleColors';
import { useAppStore } from './app';

export const useAffixesStore = defineStore('affixes', () => {
  const appStore = useAppStore();

  const loading = ref(false);
  const saving = ref(false);
  const error = ref<string | null>(null);

  const presets = ref<PresetSummary[]>([]);
  const activePresetName = ref('');
  const catalog = ref<AffixCatalogDto | null>(null);
  const rules = ref<PresetRulesDto | null>(null);

  const category = ref<WorkbenchCategory>('affix');
  const searchQuery = ref('');
  const selectedClassIndex = ref<number | null>(null);
  const selectedSlotKey = ref<string>('');
  const onlySelected = ref(false);
  const onlyTempering = ref(false);
  const onlySeasonalCharm = ref(false);
  const onlySeasonalSigils = ref(false);
  const activeColorKey = ref<RuleColorKey>('green');

  // Enchant Pool Drawer state
  const enchantPoolOpen = ref(false);
  const enchantPoolLoading = ref(false);
  const enchantSlotKey = ref('ring');
  const enchantClassIndex = ref<number>(-1);
  const enchantQuery = ref('');
  const enchantResult = ref<EnchantPoolResultDto | null>(null);

  // O(1) lookup indexes built from rules
  const affixRuleMap = computed(() => {
    const map = new Map<string, PresetRuleEntryDto[]>();
    for (const r of rules.value?.affixes ?? []) {
      const list = map.get(r.id);
      if (list) list.push(r);
      else map.set(r.id, [r]);
    }
    return map;
  });

  const aspectRuleMap = computed(() => {
    const map = new Map<string, PresetRuleEntryDto[]>();
    for (const r of rules.value?.aspects ?? []) {
      const list = map.get(r.id);
      if (list) list.push(r);
      else map.set(r.id, [r]);
    }
    return map;
  });

  const uniqueRuleMap = computed(() => {
    const map = new Map<string, PresetRuleEntryDto>();
    for (const r of rules.value?.uniques ?? []) map.set(r.id, r);
    return map;
  });

  const sigilRuleMap = computed(() => {
    const map = new Map<string, PresetRuleEntryDto>();
    for (const r of rules.value?.sigils ?? []) map.set(r.id, r);
    return map;
  });

  const runeRuleMap = computed(() => {
    const map = new Map<string, PresetRuleEntryDto>();
    for (const r of rules.value?.runes ?? []) map.set(r.id, r);
    return map;
  });

  const categoryCounts = computed(() => ({
    affix: rules.value?.affixes.length ?? 0,
    aspect: rules.value?.aspects.length ?? 0,
    unique: rules.value?.uniques.length ?? 0,
    sigil: rules.value?.sigils.length ?? 0,
    rune: rules.value?.runes.length ?? 0,
  }));

  function sortSelectedFirst<T extends { id: string }>(
    items: T[],
    ruleMap: Map<string, unknown>,
  ): T[] {
    return [...items].sort((a, b) => {
      const aOn = ruleMap.has(a.id) ? 1 : 0;
      const bOn = ruleMap.has(b.id) ? 1 : 0;
      return bOn - aOn;
    });
  }

  const filteredAffixes = computed<CatalogAffixDto[]>(() => {
    const list = catalog.value?.affixes ?? [];
    const q = searchQuery.value.trim().toLowerCase();
    const cls = selectedClassIndex.value;
    const slot = selectedSlotKey.value;
    const ruleMap = affixRuleMap.value;

    const matched = list.filter((item) => {
      if (onlyTempering.value && !item.isTempering) return false;
      if (onlySeasonalCharm.value && !item.isSeasonalCharm) return false;
      if (cls !== null && !item.allowedClasses.includes(cls)) return false;
      if (slot && item.allowedSlots.length > 0 && !item.allowedSlots.includes(slot)) return false;
      if (onlySelected.value && !ruleMap.has(item.id)) return false;
      if (q && !item.description.toLowerCase().includes(q) && !item.id.toLowerCase().includes(q)) {
        return false;
      }
      return true;
    });
    return sortSelectedFirst(matched, ruleMap);
  });

  const filteredAspects = computed<CatalogAspectDto[]>(() => {
    const list = catalog.value?.aspects ?? [];
    const q = searchQuery.value.trim().toLowerCase();
    const cls = selectedClassIndex.value;
    const slot = selectedSlotKey.value;
    const ruleMap = aspectRuleMap.value;

    const matched = list.filter((item) => {
      if (cls !== null && !item.allowedClasses.includes(cls)) return false;
      if (slot && item.allowedSlots.length > 0 && !item.allowedSlots.includes(slot)) return false;
      if (onlySelected.value && !ruleMap.has(item.id)) return false;
      if (
        q &&
        !item.name.toLowerCase().includes(q) &&
        !item.description.toLowerCase().includes(q) &&
        !item.category.toLowerCase().includes(q)
      ) {
        return false;
      }
      return true;
    });
    return sortSelectedFirst(matched, ruleMap);
  });

  const filteredUniques = computed<CatalogUniqueDto[]>(() => {
    const list = catalog.value?.uniques ?? [];
    const q = searchQuery.value.trim().toLowerCase();
    const cls = selectedClassIndex.value;
    const slot = selectedSlotKey.value;
    const ruleMap = uniqueRuleMap.value;

    const matched = list.filter((item) => {
      if (cls !== null && !item.allowedClasses.includes(cls)) return false;
      if (slot && item.allowedSlots.length > 0 && !item.allowedSlots.includes(slot)) return false;
      if (onlySelected.value && !ruleMap.has(item.id)) return false;
      if (q && !item.name.toLowerCase().includes(q) && !item.description.toLowerCase().includes(q)) {
        return false;
      }
      return true;
    });
    return sortSelectedFirst(matched, ruleMap);
  });

  const filteredSigils = computed<CatalogSigilDto[]>(() => {
    const list = catalog.value?.sigils ?? [];
    const q = searchQuery.value.trim().toLowerCase();
    const ruleMap = sigilRuleMap.value;

    const matched = list.filter((item) => {
      if (onlySeasonalSigils.value && !item.isSeasonal) return false;
      if (onlySelected.value && !ruleMap.has(item.id)) return false;
      if (
        q &&
        !item.name.toLowerCase().includes(q) &&
        !item.description.toLowerCase().includes(q) &&
        !item.zone.toLowerCase().includes(q)
      ) {
        return false;
      }
      return true;
    });
    return sortSelectedFirst(matched, ruleMap);
  });

  const filteredRunes = computed<CatalogRuneDto[]>(() => {
    const list = catalog.value?.runes ?? [];
    const q = searchQuery.value.trim().toLowerCase();
    const ruleMap = runeRuleMap.value;

    const matched = list.filter((item) => {
      if (onlySelected.value && !ruleMap.has(item.id)) return false;
      if (
        q &&
        !item.name.toLowerCase().includes(q) &&
        !item.description.toLowerCase().includes(q) &&
        !item.runeType.toLowerCase().includes(q)
      ) {
        return false;
      }
      return true;
    });
    return sortSelectedFirst(matched, ruleMap);
  });

  const activeItems = computed(() => {
    switch (category.value) {
      case 'affix':
        return filteredAffixes.value;
      case 'aspect':
        return filteredAspects.value;
      case 'unique':
        return filteredUniques.value;
      case 'sigil':
        return filteredSigils.value;
      case 'rune':
      default:
        return filteredRunes.value;
    }
  });

  async function loadWorkbench(forceCatalog = false): Promise<void> {
    loading.value = true;
    error.value = null;
    try {
      const [presetList, loadedCatalog] = await Promise.all([
        presetsApi.list(),
        !catalog.value || forceCatalog ? affixesApi.getCatalog() : Promise.resolve(catalog.value),
      ]);
      presets.value = presetList.presets;
      activePresetName.value = presetList.activePresetName;
      catalog.value = loadedCatalog;

      rules.value = await affixesApi.getPresetRules(activePresetName.value || undefined);
    } catch (err) {
      error.value = err instanceof Error ? err.message : String(err);
    } finally {
      loading.value = false;
    }
  }

  async function switchPreset(presetName: string): Promise<void> {
    const res = await presetsApi.activate(presetName);
    activePresetName.value = res.activePresetName;
    presets.value = presets.value.map((p) => ({
      ...p,
      isActive: p.name.toLowerCase() === res.activePresetName.toLowerCase(),
    }));
    rules.value = await affixesApi.getPresetRules(res.activePresetName);
    await appStore.loadBootstrap();
  }

  async function toggleSlotMatrix(params: {
    category: WorkbenchCategory;
    id: string;
    type?: string;
    enabled: boolean;
    isGreater?: boolean;
    isTempered?: boolean;
    isImplicit?: boolean;
    isAnyType?: boolean;
  }): Promise<void> {
    saving.value = true;
    try {
      rules.value = await affixesApi.toggleSlotMatrix({
        presetName: activePresetName.value || undefined,
        colorKey: activeColorKey.value,
        ...params,
      });
    } finally {
      saving.value = false;
    }
  }

  async function updateRuleColor(
    cat: WorkbenchCategory,
    id: string,
    colorKey: RuleColorKey,
    type?: string,
    flags?: { isGreater?: boolean; isTempered?: boolean; isImplicit?: boolean },
  ): Promise<void> {
    saving.value = true;
    try {
      rules.value = await affixesApi.updateRuleColor({
        presetName: activePresetName.value || undefined,
        category: cat,
        id,
        type,
        colorKey,
        ...flags,
      });
    } finally {
      saving.value = false;
    }
  }

  async function setRuleFlags(params: {
    id: string;
    type: string;
    isGreater?: boolean;
    isTempered?: boolean;
    isImplicit?: boolean;
    isAnyType?: boolean;
  }): Promise<void> {
    saving.value = true;
    try {
      rules.value = await affixesApi.setRuleFlags({
        presetName: activePresetName.value || undefined,
        ...params,
      });
    } finally {
      saving.value = false;
    }
  }

  async function setMinimalValue(id: string, minimalValue: number): Promise<void> {
    saving.value = true;
    try {
      const res = await affixesApi.setMinimalValue(id, minimalValue);
      if (catalog.value) {
        const target = catalog.value.affixes.find((a) => a.id === id);
        if (target) target.minimalValue = res.minimalValue;
      }
    } finally {
      saving.value = false;
    }
  }

  async function setSigilTier(id: string, tier: string): Promise<void> {
    saving.value = true;
    try {
      const res = await affixesApi.setSigilTier(id, tier);
      if (catalog.value) {
        const target = catalog.value.sigils.find((s) => s.id === id);
        if (target) target.tier = res.tier;
      }
    } finally {
      saving.value = false;
    }
  }

  async function loadEnchantPool(): Promise<void> {
    enchantPoolLoading.value = true;
    try {
      enchantResult.value = await affixesApi.getEnchantPool(
        enchantSlotKey.value,
        enchantClassIndex.value,
        enchantQuery.value,
      );
    } finally {
      enchantPoolLoading.value = false;
    }
  }

  async function openEnchantPool(slotKey?: string): Promise<void> {
    if (slotKey) enchantSlotKey.value = slotKey;
    else if (selectedSlotKey.value) enchantSlotKey.value = selectedSlotKey.value;
    if (selectedClassIndex.value !== null) {
      enchantClassIndex.value = selectedClassIndex.value;
    }
    enchantPoolOpen.value = true;
    await loadEnchantPool();
  }

  function resetFilters(): void {
    searchQuery.value = '';
    selectedClassIndex.value = null;
    selectedSlotKey.value = '';
    onlySelected.value = false;
    onlyTempering.value = false;
    onlySeasonalCharm.value = false;
    onlySeasonalSigils.value = false;
  }

  return {
    loading,
    saving,
    error,
    presets,
    activePresetName,
    catalog,
    rules,
    category,
    searchQuery,
    selectedClassIndex,
    selectedSlotKey,
    onlySelected,
    onlyTempering,
    onlySeasonalCharm,
    onlySeasonalSigils,
    activeColorKey,
    enchantPoolOpen,
    enchantPoolLoading,
    enchantSlotKey,
    enchantClassIndex,
    enchantQuery,
    enchantResult,
    affixRuleMap,
    aspectRuleMap,
    uniqueRuleMap,
    sigilRuleMap,
    runeRuleMap,
    categoryCounts,
    filteredAffixes,
    filteredAspects,
    filteredUniques,
    filteredSigils,
    filteredRunes,
    activeItems,
    loadWorkbench,
    switchPreset,
    toggleSlotMatrix,
    updateRuleColor,
    setRuleFlags,
    setMinimalValue,
    setSigilTier,
    loadEnchantPool,
    openEnchantPool,
    resetFilters,
  };
});
