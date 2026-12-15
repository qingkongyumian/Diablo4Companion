<script setup lang="ts">
import {
  TabsContent,
  TabsIndicator,
  TabsList,
  TabsRoot,
  TabsTrigger,
} from 'reka-ui';
import { cn } from '@/lib/cn';

export interface TabItem {
  value: string;
  label: string;
  badge?: string | number;
  disabled?: boolean;
}

interface Props {
  modelValue: string;
  items: TabItem[];
  variant?: 'underline' | 'segmented';
  class?: string;
}

withDefaults(defineProps<Props>(), {
  variant: 'underline',
  class: undefined,
});

const emit = defineEmits<{
  'update:modelValue': [value: string];
}>();
</script>

<template>
  <TabsRoot
    :model-value="modelValue"
    :class="cn('w-full', $props.class)"
    @update:model-value="emit('update:modelValue', String($event))"
  >
    <TabsList
      :class="
        variant === 'underline'
          ? 'relative flex items-center gap-1 border-b border-edge-subtle'
          : 'inline-flex items-center gap-1 rounded-md border border-edge-subtle bg-surface-1 p-1'
      "
    >
      <TabsIndicator
        v-if="variant === 'underline'"
        class="absolute bottom-0 left-0 h-[2px] w-[var(--reka-tabs-indicator-size)] translate-x-[var(--reka-tabs-indicator-position)] bg-ink-gold transition-[width,transform] duration-150 ease-out"
      />
      <TabsTrigger
        v-for="item in items"
        :key="item.value"
        :value="item.value"
        :disabled="item.disabled"
        :class="
          variant === 'underline'
            ? 'inline-flex items-center gap-1.5 px-3 py-2 text-[13px] leading-[20px] font-medium text-ink-secondary transition-colors duration-120 hover:text-ink-primary data-[state=active]:text-ink-gold disabled:opacity-40 cursor-pointer'
            : 'inline-flex items-center gap-1.5 rounded-sm px-2.5 py-1 text-[12px] leading-[18px] font-medium text-ink-secondary transition-colors duration-120 hover:text-ink-primary data-[state=active]:bg-surface-3 data-[state=active]:text-ink-gold disabled:opacity-40 cursor-pointer'
        "
      >
        <span>{{ item.label }}</span>
        <span
          v-if="item.badge !== undefined"
          class="rounded-sm bg-surface-2 px-1.5 text-[11px] leading-[15px] font-semibold tabular-nums text-ink-muted"
        >
          {{ item.badge }}
        </span>
      </TabsTrigger>
    </TabsList>

    <TabsContent
      v-for="item in items"
      :key="item.value"
      :value="item.value"
      class="pt-3 focus:outline-none"
    >
      <slot :name="item.value" />
    </TabsContent>
  </TabsRoot>
</template>
