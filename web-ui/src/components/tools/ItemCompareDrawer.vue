<script setup lang="ts">
import { ArrowLeftRight, Check, Flame, RotateCcw, Sparkles, X } from 'lucide-vue-next';
import { AppBadge, AppButton, AppDrawer } from '@/components/ui';
import { useToolsStore } from '@/stores/tools';

const tools = useToolsStore();
</script>

<template>
  <AppDrawer
    :open="tools.activeDrawer === 'compare'"
    width="480"
    title="装备 A vs B 智能对比"
    subtitle="基于当前启用 BD 词缀权重打分，自动给出附魔替换建议"
    @update:open="!$event && tools.closeDrawer()"
  >
    <div v-if="tools.compareState" class="space-y-3">
      <!-- 采集模式控制条 -->
      <div class="flex flex-wrap items-center gap-1.5">
        <AppButton
          :variant="tools.compareState.captureMode === 'AutoAlternate' ? 'primary' : 'secondary'"
          size="sm"
          @click="tools.controlCompare(tools.compareState.captureMode === 'AutoAlternate' ? 'idle' : 'auto')"
        >
          {{ tools.compareState.captureMode === 'AutoAlternate' ? '自动交替采集中' : '开始悬停交替采集' }}
        </AppButton>
        <AppButton
          :variant="tools.compareState.captureMode === 'CaptureA' ? 'primary' : 'secondary'"
          size="sm"
          @click="tools.controlCompare('captureA')"
        >
          采装备 A
        </AppButton>
        <AppButton
          :variant="tools.compareState.captureMode === 'CaptureB' ? 'primary' : 'secondary'"
          size="sm"
          @click="tools.controlCompare('captureB')"
        >
          采装备 B
        </AppButton>
        <AppButton
          variant="icon"
          size="sm"
          tooltip="对调 A / B 装备"
          @click="tools.controlCompare('swap')"
        >
          <ArrowLeftRight class="h-3.5 w-3.5" />
        </AppButton>
        <AppButton
          variant="icon"
          size="sm"
          tooltip="清空对比槽位"
          @click="tools.controlCompare('clear')"
        >
          <RotateCcw class="h-3.5 w-3.5" />
        </AppButton>
      </div>

      <!-- 裁决结论卡 -->
      <div class="rounded-md border border-edge-gold bg-brand-gold-soft/25 p-3 space-y-1.5">
        <div class="flex items-center justify-between gap-2">
          <p class="text-[14px] leading-[20px] font-bold text-ink-gold">
            {{ tools.compareState.verdict.headline }}
          </p>
          <AppBadge
            v-if="tools.compareState.verdict.winnerKey === 'A' || tools.compareState.verdict.winnerKey === 'B'"
            tone="gold"
            size="sm"
          >
            +{{ tools.compareState.verdict.deltaPercent.toFixed(1) }}%
          </AppBadge>
        </div>
        <p class="text-[12px] leading-[18px] text-ink-secondary tabular-nums">
          {{ tools.compareState.verdict.detailReason }}
        </p>
        <p
          v-if="tools.compareState.verdict.enchantTip"
          class="rounded-sm bg-surface-2 px-2 py-1.5 text-[12px] leading-[18px] text-ink-primary"
        >
          {{ tools.compareState.verdict.enchantTip }}
        </p>
      </div>

      <!-- 双槽词缀逐条对比 -->
      <div class="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
        <div
          v-for="(slot, key) in { A: tools.compareState.slotA, B: tools.compareState.slotB }"
          :key="key"
          :class="[
            'rounded-md border p-2.5 space-y-2',
            tools.compareState.verdict.winnerKey === key
              ? 'border-edge-gold bg-surface-2'
              : 'border-edge-subtle bg-surface-1',
          ]"
        >
          <div class="flex items-center justify-between border-b border-edge-subtle pb-1.5">
            <span class="text-[13px] leading-[20px] font-semibold text-ink-primary">
              装备 {{ key }}
            </span>
            <AppBadge tone="neutral" size="sm">
              {{ key === 'A' ? tools.compareState.verdict.scoreA : tools.compareState.verdict.scoreB }} 分
            </AppBadge>
          </div>

          <template v-if="slot">
            <div class="flex items-center justify-between text-[11px] leading-[15px] text-ink-muted tabular-nums">
              <span>{{ slot.itemType }} · 装等 {{ slot.itemPower }}</span>
              <span v-if="slot.isUnique" class="text-rarity-unique">暗金</span>
            </div>

            <div class="space-y-1">
              <div
                v-for="(af, idx) in slot.affixes"
                :key="idx"
                class="flex items-start gap-1.5 text-[12px] leading-[18px]"
              >
                <Check
                  v-if="af.isTargetMatch"
                  class="mt-0.5 h-3.5 w-3.5 shrink-0 text-status-success"
                />
                <X
                  v-else
                  class="mt-0.5 h-3.5 w-3.5 shrink-0 text-ink-muted"
                />
                <span :class="af.isTargetMatch ? 'text-ink-primary' : 'text-ink-muted'">
                  {{ af.displayText }}
                </span>
                <Sparkles v-if="af.isGreater" class="mt-0.5 h-3 w-3 shrink-0 text-d4-greater" />
                <Flame v-else-if="af.isTempered" class="mt-0.5 h-3 w-3 shrink-0 text-d4-tempered" />
              </div>
            </div>
          </template>

          <p v-else class="py-6 text-center text-[12px] leading-[18px] text-ink-muted">
            游戏内悬停装备即可录入
          </p>
        </div>
      </div>
    </div>
  </AppDrawer>
</template>
