<script setup lang="ts">
import { ref } from 'vue';
import { Check, Copy, Plus, RotateCcw, Sparkles, Undo2 } from 'lucide-vue-next';
import { AppBadge, AppButton, AppDrawer, AppSelect, type SelectOption } from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { useToolsStore } from '@/stores/tools';

const tools = useToolsStore();
const toast = useToast();
const copied = ref(false);

const bossOptions: SelectOption[] = [
  { value: '督瑞尔', label: '督瑞尔 (Duriel)' },
  { value: '安达莉尔', label: '安达莉尔 (Andariel)' },
  { value: '格里戈利', label: '格里戈利 (Grigoire)' },
  { value: '瓦尔申', label: '瓦尔申 (Varshan)' },
  { value: '齐尔领主', label: '齐尔领主 (Lord Zir)' },
  { value: '冰中野兽', label: '冰中野兽 (Beast in Ice)' },
  { value: '巴图克', label: '巴图克 (Bartuc)' },
];

async function copyReport() {
  const txt = tools.bossPartyState?.reportText;
  if (!txt) return;
  try {
    await navigator.clipboard.writeText(txt);
    copied.value = true;
    toast.success('已复制车队战报到剪贴板');
    setTimeout(() => {
      copied.value = false;
    }, 1800);
  } catch {
    toast.info('已生成战报');
  }
}

async function editMemberName(index: number, currentName: string, currentRemaining: number, nextName: string) {
  const trimmed = nextName.trim();
  if (!trimmed || trimmed === currentName) return;
  await tools.bossPartyAction({
    action: 'updateMember',
    index,
    name: trimmed,
    remainingSets: currentRemaining,
  });
}

async function adjustTickets(index: number, name: string, nextRemaining: number) {
  await tools.bossPartyAction({
    action: 'updateMember',
    index,
    name,
    remainingSets: Math.max(0, nextRemaining),
  });
}
</script>

<template>
  <AppDrawer
    :open="tools.activeDrawer === 'bossParty'"
    width="480"
    title="4 人 Boss AA 车队追踪"
    subtitle="记录每人出票轮次、余票与神话紫装出货数，一键复制微信/QQ战报"
    @update:open="!$event && tools.closeDrawer()"
  >
    <div v-if="tools.bossPartyState" class="space-y-3">
      <!-- Boss 选择 & 统计汇总 -->
      <div class="grid grid-cols-[1fr_auto_auto] items-end gap-2">
        <div>
          <label class="mb-1 block text-[11px] leading-[15px] text-ink-muted">当前讨伐首领</label>
          <AppSelect
            :model-value="tools.bossPartyState.state.bossName"
            :options="bossOptions"
            @update:model-value="tools.bossPartyAction({ action: 'setBoss', bossName: $event })"
          />
        </div>
        <div class="rounded-md border border-edge-subtle bg-surface-2 px-3 py-1.5 text-center">
          <p class="text-[11px] leading-[15px] text-ink-muted">已刷轮数</p>
          <p class="text-[15px] leading-[20px] font-bold text-ink-primary tabular-nums">
            {{ tools.bossPartyState.state.totalRuns }}
          </p>
        </div>
        <div class="rounded-md border border-edge-gold bg-brand-gold-soft/25 px-3 py-1.5 text-center">
          <p class="text-[11px] leading-[15px] text-ink-muted">神话紫装</p>
          <p class="text-[15px] leading-[20px] font-bold text-rarity-mythic tabular-nums">
            {{ tools.bossPartyState.state.mythicDrops }}
          </p>
        </div>
      </div>

      <!-- 主操作条 -->
      <div class="flex flex-wrap items-center gap-1.5">
        <AppButton variant="primary" size="sm" @click="tools.bossPartyAction({ action: 'recordTurn' })">
          <Plus class="h-3.5 w-3.5" />
          当前轮次 +1（自动流转）
        </AppButton>
        <AppButton
          variant="secondary"
          size="sm"
          :disabled="!tools.bossPartyState.state.canUndo"
          @click="tools.bossPartyAction({ action: 'undo' })"
        >
          <Undo2 class="h-3.5 w-3.5" />
          撤销上一轮
        </AppButton>
        <AppButton variant="secondary" size="sm" @click="tools.bossPartyAction({ action: 'mythic', delta: 1 })">
          <Sparkles class="h-3.5 w-3.5 text-rarity-mythic" />
          紫装 +1
        </AppButton>
        <AppButton variant="icon" size="sm" tooltip="重置本轮车队计数" @click="tools.bossPartyAction({ action: 'reset' })">
          <RotateCcw class="h-3.5 w-3.5" />
        </AppButton>
      </div>

      <!-- 4 位队员轮次卡 -->
      <div class="space-y-2">
        <div
          v-for="m in tools.bossPartyState.state.members"
          :key="m.index"
          :class="[
            'flex items-center justify-between gap-2 rounded-md border p-2.5',
            tools.bossPartyState.state.currentTurnIndex === m.index
              ? 'border-edge-gold bg-brand-gold-soft/20'
              : 'border-edge-subtle bg-surface-1',
          ]"
        >
          <div class="min-w-0 flex-1 space-y-1">
            <div class="flex items-center gap-2">
              <AppBadge
                :tone="tools.bossPartyState.state.currentTurnIndex === m.index ? 'gold' : 'neutral'"
                size="sm"
              >
                {{ tools.bossPartyState.state.currentTurnIndex === m.index ? '本轮开票' : `#${m.index + 1}` }}
              </AppBadge>
              <input
                type="text"
                :value="m.name"
                class="min-w-0 flex-1 rounded-sm border border-transparent bg-transparent px-1 py-0.5 text-[13px] leading-[20px] font-medium text-ink-primary focus:border-edge-gold focus:bg-surface-2 focus:outline-none"
                @blur="editMemberName(m.index, m.name, m.remainingSets, ($event.target as HTMLInputElement).value)"
              />
            </div>
            <p class="text-[11px] leading-[15px] text-ink-muted tabular-nums">
              已开 {{ m.summonsPaid }} 轮 · 剩余 {{ m.remainingSets }} 轮门票
            </p>
          </div>

          <div class="flex shrink-0 items-center gap-1">
            <AppButton
              variant="secondary"
              size="sm"
              @click="adjustTickets(m.index, m.name, m.remainingSets - 1)"
            >
              -票
            </AppButton>
            <AppButton
              variant="secondary"
              size="sm"
              @click="adjustTickets(m.index, m.name, m.remainingSets + 1)"
            >
              +票
            </AppButton>
            <AppButton
              variant="ghost"
              size="sm"
              @click="tools.bossPartyAction({ action: 'recordMember', index: m.index })"
            >
              记他开一轮
            </AppButton>
          </div>
        </div>
      </div>

      <!-- 战报预览 & 复制 -->
      <div class="rounded-md border border-edge-subtle bg-surface-2 p-2.5 space-y-2">
        <div class="flex items-center justify-between">
          <span class="text-[12px] leading-[18px] font-semibold text-ink-secondary">车队战报预览</span>
          <AppButton variant="secondary" size="sm" @click="copyReport">
            <Check v-if="copied" class="h-3.5 w-3.5 text-status-success" />
            <Copy v-else class="h-3.5 w-3.5" />
            {{ copied ? '已复制' : '复制战报' }}
          </AppButton>
        </div>
        <pre class="whitespace-pre-wrap font-mono text-[11px] leading-[16px] text-ink-secondary">{{ tools.bossPartyState.reportText }}</pre>
      </div>
    </div>
  </AppDrawer>
</template>
