<script setup lang="ts">
import { computed } from 'vue';
import { cva } from 'class-variance-authority';
import { cn } from '@/lib/cn';

export type BadgeTone = 'neutral' | 'gold' | 'success' | 'info' | 'warning' | 'danger';
export type BadgeSize = 'sm' | 'md';

const badgeVariants = cva(
  'inline-flex items-center gap-1 rounded-sm border px-2 font-semibold tabular-nums whitespace-nowrap select-none',
  {
    variants: {
      tone: {
        neutral: 'bg-surface-2 text-ink-secondary border-edge-subtle',
        gold: 'bg-brand-gold-soft text-ink-gold border-edge-gold',
        success: 'bg-status-success/12 text-status-success border-status-success/40',
        info: 'bg-status-info/12 text-status-info border-status-info/40',
        warning: 'bg-status-warning/12 text-status-warning border-status-warning/40',
        danger: 'bg-status-danger/12 text-status-danger border-status-danger/40',
      },
      size: {
        sm: 'h-[20px] text-[11px] leading-[15px]',
        md: 'h-[22px] text-[11px] leading-[15px]',
      },
    },
    defaultVariants: {
      tone: 'neutral',
      size: 'sm',
    },
  },
);

interface Props {
  tone?: BadgeTone;
  size?: BadgeSize;
  class?: string;
}

const props = withDefaults(defineProps<Props>(), {
  tone: 'neutral',
  size: 'sm',
  class: undefined,
});

const classes = computed(() =>
  cn(badgeVariants({ tone: props.tone, size: props.size }), props.class),
);
</script>

<template>
  <span :class="classes">
    <slot />
  </span>
</template>
