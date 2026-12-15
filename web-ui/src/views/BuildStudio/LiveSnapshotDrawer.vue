<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import {
  ArrowLeftRight,
  Bot,
  ClipboardCopy,
  Lock,
  LockOpen,
  Plus,
  Radio,
  Skull,
  Sparkles,
  Trash2,
  UserPlus,
  Wrench,
} from 'lucide-vue-next';
import { advisorApi } from '@/api/endpoints';
import {
  AppBadge,
  AppButton,
  AppCard,
  AppDrawer,
  AppEmptyState,
  AppInput,
  AppModal,
  AppSelect,
} from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { useStudioStore } from '@/stores/studio';

const studio = useStudioStore();
const toast = useToast();

const showNewProfileInput = ref(false);
const newProfileName = ref('');
const clearConfirmOpen = ref(false);
const editingAffixKey = ref<string | null>(null);
const editingAffixVal = ref('');
const savingAffix = ref(false);

watch(() => [studio.diagnostics?.activeProfile, studio.drawerOpen], () => {
  editingAffixKey.value = null;
});
watch(() => [studio.drawerOpen, studio.selectedSlotKey], () => {
  if (studio.drawerOpen && studio.selectedSlotKey) {
    document.querySelector<HTMLElement>('[data-selected-snapshot]')?.scrollIntoView?.({ block: 'center' });
  }
}, { flush: 'post' });

const profileOptions = computed(() =>
  (studio.diagnostics?.profiles ?? ['默认角色']).map((p) => ({
    value: p,
    label: p,
  })),
);

const report = computed(() => studio.diagnostics?.report ?? null);

async function submitCreateProfile() {
  const clean = newProfileName.value.trim();
  if (!clean) return;
  await studio.createProfile(clean);
  newProfileName.value = '';
  showNewProfileInput.value = false;
  toast.success(`已创建并切换角色档案：${clean}`);
}

async function handleDeleteCurrentProfile() {
  const cur = studio.diagnostics?.activeProfile;
  if (!cur || cur === '默认角色') {
    toast.warning('默认角色档案不可删除');
    return;
  }
  await studio.deleteProfile(cur);
  toast.info(`已删除角色档案：${cur}`);
}

function startEditAffix(slotKey: string, idx: number, currentVal: number) {
  editingAffixKey.value = `${slotKey}:${idx}`;
  editingAffixVal.value = String(currentVal);
}

async function commitEditAffix(slotKey: string, idx: number) {
  if (savingAffix.value || !editingAffixVal.value.trim()) return;
  const num = Number(editingAffixVal.value);
  if (!Number.isFinite(num)) {
    toast.warning('请输入有效数字');
    return;
  }
  savingAffix.value = true;
  try {
    await studio.updateAffixValue(slotKey, idx, num);
    editingAffixKey.value = null;
    toast.success('词缀数值已更新');
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  } finally {
    savingAffix.value = false;
  }
}

function openFullCompareTab() {
  studio.drawerOpen = false;
  studio.activeTab = 'compare';
}

async function quickCopyAiPrompt() {
  try {
    const res = await advisorApi.copyPrompt({
      presetName: studio.context?.presetName || undefined,
      detail: 'Comparison',
      focus: 'FullBuild',
    });
    toast.success(`已复制 AI 诊断提问（${res.charCount} 字）`);
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}
</script>

<template>
  <AppDrawer
    v-model:open="studio.drawerOpen"
    title="实机装备对比与短板诊断"
    :subtitle="`目标 BD：${report?.presetName ?? studio.context?.presetName ?? '未选择'}`"
    width="480"
    :modal="false"
  >
    <div class="space-y-4">
      <!-- 档案切换与录制控制 -->
      <AppCard variant="elevated" padding="sm" class="space-y-2.5">
        <div class="flex items-center gap-2">
          <div class="min-w-0 flex-1">
            <AppSelect
              :model-value="studio.diagnostics?.activeProfile ?? '默认角色'"
              :options="profileOptions"
              @update:model-value="studio.switchProfile($event)"
            />
          </div>
          <AppButton
            variant="icon"
            size="sm"
            tooltip="新建角色档案"
            @click="showNewProfileInput = !showNewProfileInput"
          >
            <UserPlus class="h-4 w-4" />
          </AppButton>
          <AppButton
            variant="icon"
            size="sm"
            tooltip="删除当前自定义档案"
            :disabled="(studio.diagnostics?.activeProfile ?? '默认角色') === '默认角色'"
            @click="handleDeleteCurrentProfile"
          >
            <Trash2 class="h-4 w-4" />
          </AppButton>
        </div>

        <div v-if="showNewProfileInput" class="flex items-center gap-2">
          <AppInput
            v-model="newProfileName"
            placeholder="输入角色名，例如：S16 法师冲层"
            @keyup.enter="submitCreateProfile"
          />
          <AppButton variant="primary" size="sm" @click="submitCreateProfile">
            <Plus class="h-3.5 w-3.5" />
            <span>创建</span>
          </AppButton>
        </div>

        <div class="flex flex-wrap items-center justify-between gap-2 pt-1">
          <AppButton
            :variant="studio.isCapturing ? 'primary' : 'secondary'"
            size="sm"
            @click="studio.toggleCapture()"
          >
            <Radio class="h-3.5 w-3.5" />
            <span>{{ studio.isCapturing ? '停止录制装备' : '开启录制装备' }}</span>
          </AppButton>

          <div class="flex items-center gap-1.5">
            <AppButton variant="ghost" size="sm" @click="studio.swapRings()">
              <ArrowLeftRight class="h-3.5 w-3.5" />
              <span>互换戒指</span>
            </AppButton>
            <AppButton variant="danger" size="sm" @click="clearConfirmOpen = true">
              <span>清空</span>
            </AppButton>
          </div>
        </div>

        <div class="flex flex-wrap items-center gap-1.5 border-t border-edge-subtle pt-2">
          <AppButton variant="secondary" size="sm" class="flex-1" @click="openFullCompareTab">
            <Bot class="h-3.5 w-3.5 text-ink-gold" />
            <span>完整对比与完善路线</span>
          </AppButton>
          <AppButton variant="secondary" size="sm" class="flex-1" @click="quickCopyAiPrompt">
            <ClipboardCopy class="h-3.5 w-3.5" />
            <span>复制发给 AI</span>
          </AppButton>
        </div>
      </AppCard>

      <!-- 成型度进度条与 3 大优先级卡片 -->
      <AppCard v-if="report" variant="elevated" padding="sm" class="space-y-3">
        <div class="flex items-center justify-between">
          <span class="text-[13px] leading-[20px] font-semibold text-ink-primary">整体成型度</span>
          <span class="text-[16px] leading-[22px] font-bold tabular-nums text-ink-gold">
            {{ report.overallReadinessPercent }}%
            <span class="text-[12px] leading-[18px] font-normal text-ink-muted">
              ({{ report.capturedSlotCount }}/{{ report.activeSlotCount }} 部位)
            </span>
          </span>
        </div>

        <div class="h-2 w-full overflow-hidden rounded-full bg-surface-0">
          <div
            class="h-full rounded-full bg-status-success transition-[width] duration-200"
            :style="{ width: `${Math.min(100, report.overallReadinessPercent)}%` }"
          />
        </div>

        <div class="space-y-2">
          <div
            v-if="report.worstGapSlot"
            class="rounded-sm border border-status-danger/40 bg-status-danger/10 p-2.5 text-[12px] leading-[18px]"
          >
            <div class="flex items-center gap-1.5 font-semibold text-status-danger">
              <Wrench class="h-3.5 w-3.5" />
              <span>最大短板 · {{ report.worstGapSlot.slotDisplayName }}</span>
            </div>
            <p class="mt-0.5 text-ink-secondary">{{ report.worstGapSlot.recommendedAction }}</p>
          </div>

          <div
            v-if="report.bestEnchantSlot"
            class="rounded-sm border border-status-info/40 bg-status-info/10 p-2.5 text-[12px] leading-[18px]"
          >
            <div class="flex items-center gap-1.5 font-semibold text-status-info">
              <Sparkles class="h-3.5 w-3.5" />
              <span>秘术师洗词缀优先 · {{ report.bestEnchantSlot.slotDisplayName }}</span>
            </div>
            <p class="mt-0.5 text-ink-secondary">{{ report.bestEnchantSlot.recommendedAction }}</p>
          </div>

          <div
            v-if="report.priorityBoss"
            class="rounded-sm border border-edge-gold bg-brand-gold-soft p-2.5 text-[12px] leading-[18px]"
          >
            <div class="flex items-center gap-1.5 font-semibold text-ink-gold">
              <Skull class="h-3.5 w-3.5" />
              <span>定向首领 · {{ report.priorityBoss.bossName }}</span>
            </div>
            <p class="mt-0.5 text-ink-secondary">
              {{ report.priorityBoss.location }} · 门票：{{ report.priorityBoss.materials }}
            </p>
            <p class="mt-0.5 text-status-warning">
              缺失暗金：{{ report.priorityBoss.missingUniqueNames.join('、') }}
            </p>
          </div>
        </div>
      </AppCard>

      <!-- 各部位实机详情 -->
      <div v-if="report && report.slots.length > 0" class="space-y-2">
        <AppCard
          v-for="slot in report.slots"
          :key="slot.slotKey"
          :data-selected-snapshot="studio.selectedSlotKey === slot.slotKey || undefined"
          variant="elevated"
          padding="sm"
          :class="
            studio.selectedSlotKey === slot.slotKey
              ? 'border-edge-gold-bright space-y-2'
              : 'space-y-2'
          "
        >
          <header class="flex items-center justify-between gap-2">
            <div class="flex min-w-0 items-center gap-2">
              <span class="text-[13px] leading-[20px] font-semibold text-ink-primary">
                {{ slot.slotDisplayName }}
              </span>
              <AppBadge
                :tone="
                  slot.status === 'Solid'
                    ? 'success'
                    : slot.status === 'NeedsEnchant'
                      ? 'info'
                      : slot.equippedItem
                        ? 'danger'
                        : 'neutral'
                "
                size="sm"
              >
                {{ slot.statusLabel }} · {{ slot.matchFractionText }}
              </AppBadge>
            </div>

            <div v-if="slot.equippedItem" class="flex shrink-0 items-center gap-1">
              <AppButton
                variant="icon"
                size="sm"
                :tooltip="slot.equippedItem.isLocked ? '解锁槽位' : '锁定槽位防覆盖'"
                @click="studio.toggleSlotLock(slot.slotKey)"
              >
                <Lock v-if="slot.equippedItem.isLocked" class="h-3.5 w-3.5 text-ink-gold" />
                <LockOpen v-else class="h-3.5 w-3.5" />
              </AppButton>
              <AppButton
                variant="icon"
                size="sm"
                tooltip="移除该部位快照"
                @click="studio.removeSlot(slot.slotKey)"
              >
                <Trash2 class="h-3.5 w-3.5" />
              </AppButton>
            </div>
          </header>

          <p class="text-[12px] leading-[18px] text-ink-secondary">
            {{ slot.recommendedAction }}
          </p>

          <div v-if="slot.equippedItem && slot.equippedItem.affixes.length > 0" class="space-y-1 border-t border-edge-subtle pt-2">
            <div
              v-for="aff in slot.equippedItem.affixes"
              :key="aff.index"
              class="flex items-center justify-between gap-2 rounded-sm bg-surface-1 px-2 py-1 text-[12px] leading-[18px]"
            >
              <div class="min-w-0 text-ink-secondary">
                <span v-if="aff.isLowConfidence" class="mr-1 text-status-warning">待核对</span>
                {{ aff.displayName }}
                <p v-if="aff.rawText && (aff.isLowConfidence || editingAffixKey === `${slot.slotKey}:${aff.index}`)" class="break-words text-[11px] leading-[15px] text-ink-muted">
                  识别原文 · {{ aff.rawText }}
                </p>
              </div>

              <div v-if="editingAffixKey === `${slot.slotKey}:${aff.index}`" class="flex items-center gap-1">
                <AppInput
                  v-model="editingAffixVal"
                  :aria-label="`修正${aff.displayName}`"
                  class="h-[24px] w-[72px] px-1.5 text-[12px]"
                  @keydown.esc.stop="editingAffixKey = null"
                  @keyup.enter="commitEditAffix(slot.slotKey, aff.index)"
                />
                <AppButton variant="primary" size="sm" :disabled="!editingAffixVal.trim() || savingAffix" @click="commitEditAffix(slot.slotKey, aff.index)">
                  保存
                </AppButton>
              </div>
              <button
                v-else
                type="button"
                title="点击微调实机数值"
                class="shrink-0 rounded-sm px-1.5 font-mono text-[12px] leading-[18px] tabular-nums text-ink-gold hover:bg-surface-3 cursor-pointer"
                @click="startEditAffix(slot.slotKey, aff.index, aff.value)"
              >
                {{ aff.value }}
              </button>
            </div>
          </div>
        </AppCard>
      </div>

      <AppEmptyState
        v-else
        title="尚未录制任何装备"
        description="点击上方「开启录制装备」，在游戏内悬停装备即可实时比对缺口。"
      />
    </div>

    <AppModal
      v-model:open="clearConfirmOpen"
      title="清空当前角色装备快照"
      description="清空后所有已录入部位将被移除（不影响 BD 目标方案）。"
      size="sm"
      confirm-label="确认清空"
      danger
      @confirm="clearConfirmOpen = false; studio.clearSnapshot(); toast.info('已清空当前装备快照')"
    />
  </AppDrawer>
</template>
