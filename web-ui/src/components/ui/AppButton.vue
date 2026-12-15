<script setup lang="ts">
import { computed } from 'vue';
import { cva } from 'class-variance-authority';
import { Loader2 } from 'lucide-vue-next';
import {
  TooltipContent,
  TooltipPortal,
  TooltipRoot,
  TooltipTrigger,
} from 'reka-ui';
import { cn } from '@/lib/cn';

defineOptions({ inheritAttrs: false });

export type ButtonVariant = 'primary' | 'secondary' | 'ghost' | 'danger' | 'icon';
export type ButtonSize = 'sm' | 'md';

const buttonVariants = cva(
  'inline-flex items-center justify-center gap-1.5 rounded-sm font-medium whitespace-nowrap select-none transition-[background-color,border-color,color,opacity] duration-120 ease-out focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-edge-gold-bright disabled:pointer-events-none disabled:opacity-45 cursor-pointer',
  {
    variants: {
      variant: {
        primary:
          'bg-brand-crimson text-ink-primary border border-edge-gold/70 hover:bg-brand-crimson-hover',
        secondary:
          'bg-surface-3 text-ink-primary border border-edge-strong hover:border-edge-gold hover:bg-surface-2',
        ghost:
          'bg-transparent text-ink-secondary border border-transparent hover:bg-surface-3 hover:text-ink-primary',
        danger:
          'bg-status-danger/15 text-status-danger border border-status-danger/50 hover:bg-status-danger/25',
        icon:
          'bg-transparent text-ink-secondary border border-transparent hover:bg-surface-3 hover:text-ink-primary',
      },
      size: {
        sm: 'h-[28px] px-2.5 text-[12px] leading-[18px]',
        md: 'h-[32px] px-3 text-[13px] leading-[20px]',
      },
    },
    compoundVariants: [
      { variant: 'icon', size: 'sm', class: 'h-[28px] w-[28px] px-0' },
      { variant: 'icon', size: 'md', class: 'h-[32px] w-[32px] px-0' },
    ],
    defaultVariants: {
      variant: 'secondary',
      size: 'md',
    },
  },
);

interface Props {
  variant?: ButtonVariant;
  size?: ButtonSize;
  loading?: boolean;
  disabled?: boolean;
  tooltip?: string;
  type?: 'button' | 'submit' | 'reset';
  class?: string;
}

const props = withDefaults(defineProps<Props>(), {
  variant: 'secondary',
  size: 'md',
  loading: false,
  disabled: false,
  tooltip: undefined,
  type: 'button',
  class: undefined,
});

const emit = defineEmits<{
  click: [event: MouseEvent];
}>();

const classes = computed(() =>
  cn(buttonVariants({ variant: props.variant, size: props.size }), props.class),
);

const isDisabled = computed(() => props.disabled || props.loading);

function handleClick(event: MouseEvent) {
  if (isDisabled.value) {
    event.preventDefault();
    return;
  }
  emit('click', event);
}
</script>

<template>
  <TooltipRoot v-if="tooltip" :delay-duration="120">
    <TooltipTrigger as-child>
      <button
        v-bind="$attrs"
        :type="type"
        :disabled="isDisabled"
        :aria-busy="loading || undefined"
        :aria-label="($attrs['aria-label'] as string | undefined) ?? tooltip"
        :class="classes"
        @click="handleClick"
      >
        <Loader2 v-if="loading" class="h-3.5 w-3.5 animate-spin shrink-0" />
        <slot />
      </button>
    </TooltipTrigger>
    <TooltipPortal>
      <TooltipContent
        side="bottom"
        :side-offset="6"
        class="z-50 rounded-sm border border-edge-strong bg-surface-4 px-2 py-1 text-[12px] leading-[18px] text-ink-primary"
      >
        {{ tooltip }}
      </TooltipContent>
    </TooltipPortal>
  </TooltipRoot>

  <button
    v-else
    v-bind="$attrs"
    :type="type"
    :disabled="isDisabled"
    :aria-busy="loading || undefined"
    :class="classes"
    @click="handleClick"
  >
    <Loader2 v-if="loading" class="h-3.5 w-3.5 animate-spin shrink-0" />
    <slot />
  </button>
</template>
