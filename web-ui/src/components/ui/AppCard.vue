<script setup lang="ts">
import { computed } from 'vue';
import { cva } from 'class-variance-authority';
import { cn } from '@/lib/cn';

export type CardVariant = 'panel' | 'elevated' | 'interactive';

const cardVariants = cva('rounded-md border border-edge-subtle', {
  variants: {
    variant: {
      panel: 'bg-surface-1',
      elevated: 'bg-surface-2',
      interactive:
        'bg-surface-2 transition-[background-color,border-color] duration-120 ease-out hover:bg-surface-3 hover:border-edge-gold cursor-pointer',
    },
    padding: {
      none: '',
      sm: 'p-3',
      md: 'p-4',
    },
  },
  defaultVariants: {
    variant: 'panel',
    padding: 'md',
  },
});

interface Props {
  variant?: CardVariant;
  padding?: 'none' | 'sm' | 'md';
  class?: string | (string | false)[];
}

const props = withDefaults(defineProps<Props>(), {
  variant: 'panel',
  padding: 'md',
  class: undefined,
});

const classes = computed(() =>
  cn(cardVariants({ variant: props.variant, padding: props.padding }), props.class),
);
</script>

<template>
  <div :class="classes">
    <slot />
  </div>
</template>
