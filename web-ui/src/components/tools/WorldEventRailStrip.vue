<script setup lang="ts">
import { Flame, Skull, Swords } from 'lucide-vue-next';
import { useToolsStore } from '@/stores/tools';

interface Props {
  collapsed?: boolean;
}

withDefaults(defineProps<Props>(), {
  collapsed: false,
});

const tools = useToolsStore();
</script>

<template>
  <div
    v-if="tools.worldEvents"
    :class="[
      'rounded-sm border border-edge-subtle bg-surface-2',
      collapsed ? 'px-1 py-1.5 space-y-1.5' : 'px-2 py-1.5 space-y-1',
    ]"
  >
    <template v-if="!collapsed">
      <div class="flex items-center justify-between text-[11px] leading-[15px]">
        <span class="flex items-center gap-1.5 text-ink-secondary">
          <Flame
            :class="[
              'h-3 w-3 shrink-0',
              tools.worldEvents.helltide.isActive ? 'text-status-danger' : 'text-ink-muted',
            ]"
          />
          <span>{{ tools.worldEvents.helltide.isActive ? '狂潮进行' : '狂潮待开' }}</span>
        </span>
        <span
          :class="[
            'font-mono text-[11px] leading-[15px] tabular-nums',
            tools.worldEvents.helltide.isActive ? 'font-semibold text-ink-gold' : 'text-ink-muted',
          ]"
        >
          {{ tools.worldEvents.helltide.countdownText }}
        </span>
      </div>

      <div class="flex items-center justify-between text-[11px] leading-[15px]">
        <span class="flex min-w-0 items-center gap-1.5 text-ink-secondary">
          <Skull
            :class="[
              'h-3 w-3 shrink-0',
              tools.worldEvents.worldBoss.isSoon ? 'text-status-warning' : 'text-ink-muted',
            ]"
          />
          <span class="truncate">{{ tools.worldEvents.worldBoss.detail || '世界首领' }}</span>
        </span>
        <span
          :class="[
            'font-mono text-[11px] leading-[15px] tabular-nums',
            tools.worldEvents.worldBoss.isSoon ? 'font-semibold text-status-warning' : 'text-ink-muted',
          ]"
        >
          {{ tools.worldEvents.worldBoss.countdownText }}
        </span>
      </div>

      <div class="flex items-center justify-between text-[11px] leading-[15px]">
        <span class="flex items-center gap-1.5 text-ink-secondary">
          <Swords
            :class="[
              'h-3 w-3 shrink-0',
              tools.worldEvents.legion.isSoon ? 'text-status-info' : 'text-ink-muted',
            ]"
          />
          <span>军团事件</span>
        </span>
        <span class="font-mono text-[11px] leading-[15px] tabular-nums text-ink-muted">
          {{ tools.worldEvents.legion.countdownText }}
        </span>
      </div>
    </template>

    <template v-else>
      <div
        :title="`狂潮: ${tools.worldEvents.helltide.detail} (${tools.worldEvents.helltide.countdownText})`"
        class="flex flex-col items-center gap-0.5"
      >
        <Flame
          :class="[
            'h-3.5 w-3.5',
            tools.worldEvents.helltide.isActive ? 'text-status-danger' : 'text-ink-muted',
          ]"
        />
        <span class="font-mono text-[11px] leading-[15px] tabular-nums text-ink-secondary">
          {{ tools.worldEvents.helltide.countdownText.slice(0, 2) }}m
        </span>
      </div>
      <div
        :title="`世界首领 (${tools.worldEvents.worldBoss.detail}): ${tools.worldEvents.worldBoss.countdownText}`"
        class="flex justify-center"
      >
        <Skull
          :class="[
            'h-3.5 w-3.5',
            tools.worldEvents.worldBoss.isSoon ? 'text-status-warning' : 'text-ink-muted',
          ]"
        />
      </div>
    </template>
  </div>
</template>
