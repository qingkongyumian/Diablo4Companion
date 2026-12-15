<script setup lang="ts">
import { cn } from '@/lib/cn';

interface Props {
  variant?: 'row' | 'card' | 'itemFrame';
  class?: string;
}

withDefaults(defineProps<Props>(), {
  variant: 'row',
  class: undefined,
});
</script>

<template>
  <div
    v-if="variant === 'itemFrame'"
    :class="
      cn(
        'h-[66px] w-[44px] animate-pulse rounded-sm border border-edge-subtle bg-surface-2',
        $props.class,
      )
    "
  />
  <div
    v-else-if="variant === 'card'"
    :class="
      cn(
        'space-y-2.5 rounded-md border border-edge-subtle bg-surface-2 p-3',
        $props.class,
      )
    "
  >
    <div class="h-4 w-2/5 animate-pulse rounded-sm bg-surface-3" />
    <div class="h-3 w-4/5 animate-pulse rounded-sm bg-surface-3" />
    <div class="h-3 w-3/5 animate-pulse rounded-sm bg-surface-3" />
  </div>
  <div
    v-else
    :class="
      cn(
        'h-5 w-full animate-pulse rounded-sm bg-surface-2',
        $props.class,
      )
    "
  />
</template>
