<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue';
import {
  Coins,
  Pencil,
  Plus,
  Sparkles,
  Trash2,
} from 'lucide-vue-next';
import {
  AppBadge,
  AppButton,
  AppCard,
  AppEmptyState,
  AppInput,
  AppModal,
  AppSearchInput,
  AppSkeleton,
} from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { getSlotIconUrl } from '@/lib/staticAssets';
import { useTradeStore } from '@/stores/trade';
import type { TradeItemEntryDto } from '@/api/types';

const store = useTradeStore();
const toast = useToast();

const searchRef = ref<InstanceType<typeof AppSearchInput> | null>(null);

// Add / Edit Trade Modal
const editModalOpen = ref(false);
const editingIndex = ref<number | null>(null);
const formSlot = ref('ring');
const formValue = ref('高价值关注');
const formAffixSearch = ref('');
const formSelectedAffixes = ref<{ id: string; description: string; isGreater: boolean }[]>([]);

// Delete Confirm Modal (danger)
const deleteModalOpen = ref(false);
const deleteIndex = ref<number | null>(null);

function filteredCatalogAffixes() {
  const q = formAffixSearch.value.trim().toLowerCase();
  const list = store.affixOptions;
  if (!q) return list.slice(0, 30);
  return list
    .filter((a) => a.description.toLowerCase().includes(q) || a.id.toLowerCase().includes(q))
    .slice(0, 30);
}

function openAddModal() {
  editingIndex.value = null;
  formSlot.value = 'ring';
  formValue.value = '高价值交易提醒';
  formAffixSearch.value = '';
  formSelectedAffixes.value = [];
  editModalOpen.value = true;
}

function openEditModal(item: TradeItemEntryDto) {
  editingIndex.value = item.index;
  formSlot.value = item.itemType || 'ring';
  formValue.value = item.value;
  formAffixSearch.value = '';
  formSelectedAffixes.value = item.affixes.map((a) => ({
    id: a.id,
    description: a.description,
    isGreater: a.isGreater,
  }));
  editModalOpen.value = true;
}

function toggleAffixPick(id: string, description: string) {
  const idx = formSelectedAffixes.value.findIndex((a) => a.id === id);
  if (idx >= 0) {
    formSelectedAffixes.value.splice(idx, 1);
  } else {
    formSelectedAffixes.value.push({ id, description, isGreater: false });
  }
}

async function saveTradeRule() {
  if (formSelectedAffixes.value.length === 0) {
    toast.warning('请至少勾选一条交易词缀');
    return;
  }
  const payloadAffixes = formSelectedAffixes.value.map((a) => ({
    id: a.id,
    isGreater: a.isGreater,
  }));
  try {
    if (editingIndex.value === null) {
      await store.addItem({
        itemType: formSlot.value,
        value: formValue.value,
        affixes: payloadAffixes,
      });
      toast.success('已添加交易监控条目');
    } else {
      await store.updateItem({
        index: editingIndex.value,
        itemType: formSlot.value,
        value: formValue.value,
        affixes: payloadAffixes,
      });
      toast.success('已更新交易监控条目');
    }
    editModalOpen.value = false;
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}

function openDeleteModal(index: number) {
  deleteIndex.value = index;
  deleteModalOpen.value = true;
}

async function confirmDeleteTrade() {
  if (deleteIndex.value === null) return;
  await store.deleteItem(deleteIndex.value);
  deleteModalOpen.value = false;
  toast.info('已删除该交易监控规则');
}

function handleKeyDown(e: KeyboardEvent) {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'f') {
    e.preventDefault();
    searchRef.value?.focus();
  }
}

onMounted(() => {
  void store.load();
  window.addEventListener('keydown', handleKeyDown);
});

onBeforeUnmount(() => {
  window.removeEventListener('keydown', handleKeyDown);
});
</script>

<template>
  <div class="flex h-full flex-col overflow-hidden md:flex-row">
    <!-- Template C 左侧：交易开关 + 部位筛选 -->
    <aside class="shrink-0 overflow-y-auto border-b border-edge-subtle bg-surface-1 p-3 md:w-[240px] md:border-r md:border-b-0">
      <div class="space-y-3">
        <div>
          <h1 class="font-display text-[16px] leading-[22px] font-bold text-ink-primary">
            交易监控
          </h1>
          <p class="mt-0.5 text-[11px] leading-[15px] text-ink-muted">
            高价值暗金 / 太古多词缀估值提醒
          </p>
        </div>

        <label
          v-if="store.data"
          class="flex items-center justify-between gap-2 rounded-md border border-edge-subtle bg-surface-2 px-2.5 py-2 text-[12px] leading-[18px] text-ink-primary cursor-pointer"
        >
          <span>启用游戏内交易浮层标框</span>
          <input
            type="checkbox"
            :checked="store.data.enabled"
            class="h-4 w-4 accent-edge-gold cursor-pointer"
            @change="store.setOverlayEnabled(($event.target as HTMLInputElement).checked)"
          />
        </label>

        <AppButton variant="primary" size="sm" class="w-full" @click="openAddModal">
          <Plus class="h-3.5 w-3.5" />
          新建交易关注规则
        </AppButton>

        <div v-if="store.data" class="border-t border-edge-subtle pt-2.5">
          <div class="mb-1.5 flex items-center justify-between text-[11px] leading-[15px]">
            <span class="font-semibold text-ink-muted">装备部位筛选</span>
            <button
              v-if="store.slotFilter"
              type="button"
              class="text-ink-gold hover:underline cursor-pointer"
              @click="store.slotFilter = ''"
            >
              全部
            </button>
          </div>
          <div class="grid grid-cols-2 gap-1">
            <button
              v-for="slot in store.data.slots"
              :key="slot.key"
              type="button"
              :class="[
                'rounded-sm border px-2 py-1 text-[12px] leading-[18px] transition-colors duration-120 cursor-pointer',
                store.slotFilter === slot.key
                  ? 'border-edge-gold bg-brand-gold-soft text-ink-gold'
                  : 'border-edge-subtle bg-surface-2 text-ink-secondary hover:text-ink-primary',
              ]"
              @click="store.slotFilter = store.slotFilter === slot.key ? '' : slot.key"
            >
              {{ slot.label }}
            </button>
          </div>
        </div>
      </div>
    </aside>

    <!-- Template C 右侧：检索 & 交易规则卡片 -->
    <section class="min-h-0 min-w-0 flex-1 overflow-y-auto p-3 sm:p-4 space-y-3">
      <div class="flex flex-wrap items-center justify-between gap-2">
        <AppSearchInput
          ref="searchRef"
          v-model="store.searchQuery"
          placeholder="搜索词缀、估值备注或装备部位..."
          class="w-full max-w-[380px]"
        />
        <AppBadge tone="neutral" size="sm">
          共 {{ store.filteredItems.length }} 条交易规则
        </AppBadge>
      </div>

      <div v-if="store.loading && !store.data" class="space-y-2">
        <AppSkeleton class="h-[96px]" />
        <AppSkeleton class="h-[96px]" />
      </div>

      <AppEmptyState
        v-else-if="store.filteredItems.length === 0"
        title="暂未匹配交易关注规则"
        description="添加你关注的高价值太古三词缀装备组合，打宝遇到时游戏浮层将第一时间标价提醒。"
        action-label="新建一条关注规则"
        @action="openAddModal"
      />

      <div v-else class="grid grid-cols-1 gap-2.5 lg:grid-cols-2">
        <AppCard
          v-for="item in store.filteredItems"
          :key="item.index"
          variant="elevated"
          padding="md"
          class="space-y-2.5"
        >
          <div class="flex items-start justify-between gap-2">
            <div class="flex flex-wrap items-center gap-1.5">
              <img :src="getSlotIconUrl(item.itemType)" alt="" class="h-8 w-7 object-contain" @error="($event.target as HTMLImageElement).hidden = true" />
              <AppBadge tone="info" size="sm">{{ item.itemTypeName }}</AppBadge>
              <AppBadge tone="gold" size="sm">
                <Coins class="mr-1 h-3 w-3" />
                {{ item.value || '高价值关注' }}
              </AppBadge>
            </div>
            <div class="flex shrink-0 items-center gap-1">
              <AppButton variant="icon" size="sm" tooltip="编辑交易规则" @click="openEditModal(item)">
                <Pencil class="h-3.5 w-3.5" />
              </AppButton>
              <AppButton variant="icon" size="sm" tooltip="删除交易规则" @click="openDeleteModal(item.index)">
                <Trash2 class="h-3.5 w-3.5 text-status-danger" />
              </AppButton>
            </div>
          </div>

          <div class="space-y-1 border-t border-edge-subtle pt-2">
            <div
              v-for="(af, idx) in item.affixes"
              :key="idx"
              class="flex items-center justify-between gap-2 text-[12px] leading-[18px]"
            >
              <span class="truncate text-ink-primary">{{ af.description }}</span>
              <AppBadge v-if="af.isGreater" tone="danger" size="sm" class="shrink-0">
                <Sparkles class="mr-0.5 h-3 w-3" />
                必带太古
              </AppBadge>
            </div>
          </div>
        </AppCard>
      </div>
    </section>

    <!-- 新建/编辑交易规则 Modal -->
    <AppModal
      v-model:open="editModalOpen"
      size="lg"
      :title="editingIndex === null ? '新建交易监控规则' : '编辑交易监控规则'"
      confirm-label="保存规则"
      @confirm="saveTradeRule"
    >
      <div class="space-y-3">
        <div class="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
          <div>
            <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">装备部位</label>
            <select
              v-model="formSlot"
              class="h-[34px] w-full rounded-md border border-edge-strong bg-surface-2 px-2.5 text-[13px] leading-[20px] text-ink-primary focus:border-edge-gold focus:outline-none"
            >
              <option v-for="s in store.data?.slots ?? []" :key="s.key" :value="s.key">
                {{ s.label }}
              </option>
            </select>
          </div>
          <div>
            <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">市场估值 / 备注标签</label>
            <AppInput v-model="formValue" placeholder="例如：20B+ 金币 · 极品三词缀" />
          </div>
        </div>

        <div v-if="formSelectedAffixes.length > 0" class="space-y-1.5 rounded-sm border border-edge-gold/45 bg-brand-gold-soft/15 p-2">
          <p class="text-[11px] leading-[15px] font-semibold text-ink-gold">
            已选条件词缀 ({{ formSelectedAffixes.length }}) — 可单独要求太古
          </p>
          <div class="flex flex-wrap gap-1.5">
            <div
              v-for="sel in formSelectedAffixes"
              :key="sel.id"
              class="flex items-center gap-1.5 rounded-sm border border-edge-subtle bg-surface-2 px-2 py-1 text-[12px] leading-[18px]"
            >
              <span class="max-w-[220px] truncate text-ink-primary">{{ sel.description }}</span>
              <button
                type="button"
                :class="[
                  'rounded-sm px-1 text-[11px] leading-[15px] cursor-pointer',
                  sel.isGreater ? 'bg-brand-crimson text-ink-primary' : 'bg-surface-3 text-ink-muted',
                ]"
                @click="sel.isGreater = !sel.isGreater"
              >
                太古
              </button>
              <button
                type="button"
                class="text-status-danger cursor-pointer"
                @click="toggleAffixPick(sel.id, sel.description)"
              >
                ×
              </button>
            </div>
          </div>
        </div>

        <div class="space-y-2">
          <AppSearchInput
            v-model="formAffixSearch"
            placeholder="搜索并勾选词缀条件..."
            shortcut-hint=""
          />
          <div class="max-h-[200px] space-y-1 overflow-y-auto rounded-sm border border-edge-subtle bg-surface-2 p-2">
            <button
              v-for="cand in filteredCatalogAffixes()"
              :key="cand.id"
              type="button"
              :class="[
                'flex w-full items-center justify-between rounded-sm px-2 py-1.5 text-left text-[12px] leading-[18px] cursor-pointer',
                formSelectedAffixes.some((s) => s.id === cand.id)
                  ? 'bg-brand-gold-soft text-ink-gold'
                  : 'text-ink-secondary hover:bg-surface-3 hover:text-ink-primary',
              ]"
              @click="toggleAffixPick(cand.id, cand.description)"
            >
              <span class="truncate">{{ cand.description }}</span>
              <span class="text-[11px] leading-[15px]">
                {{ formSelectedAffixes.some((s) => s.id === cand.id) ? '已选' : '+ 添加' }}
              </span>
            </button>
          </div>
        </div>
      </div>
    </AppModal>

    <AppModal
      v-model:open="deleteModalOpen"
      size="sm"
      danger
      title="删除交易监控规则"
      description="确认从 TradeItems.json 移除这条交易监控规则吗？"
      confirm-label="确认删除"
      @confirm="confirmDeleteTrade"
    />
  </div>
</template>
