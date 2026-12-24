<script setup lang="ts">
import { Check, ChevronDown } from 'lucide-vue-next';
import { ref } from 'vue';
import {
  SelectContent,
  SelectItem,
  SelectItemIndicator,
  SelectItemText,
  SelectPortal,
  SelectRoot,
  SelectTrigger,
  SelectValue,
  SelectViewport,
} from 'reka-ui';
import { cn } from '@/lib/cn';

export interface SelectOption {
  value: string;
  label: string;
  disabled?: boolean;
  prefix?: string;
  title?: string;
}

interface Props {
  modelValue?: string;
  options: SelectOption[];
  placeholder?: string;
  label?: string;
  disabled?: boolean;
  class?: string;
}

withDefaults(defineProps<Props>(), {
  modelValue: undefined,
  placeholder: '请选择',
  label: undefined,
  disabled: false,
  class: undefined,
});

const emit = defineEmits<{
  'update:modelValue': [value: string];
}>();

const open = ref(false);
defineExpose({ show: () => { open.value = true; } });
</script>

<template>
  <SelectRoot
    v-model:open="open"
    :model-value="modelValue"
    :disabled="disabled"
    @update:model-value="emit('update:modelValue', String($event))"
  >
    <SelectTrigger
      :aria-label="label"
      :class="
        cn(
          'inline-flex h-[32px] w-full items-center justify-between gap-2 rounded-md border border-edge-strong bg-surface-2 px-3 text-[13px] leading-[20px] text-ink-primary transition-[border-color] duration-120 ease-out hover:border-edge-gold focus:border-edge-gold focus:outline-none disabled:cursor-not-allowed disabled:opacity-50 cursor-pointer',
          $props.class,
        )
      "
    >
      <slot name="value"><SelectValue :placeholder="placeholder" class="truncate text-left" /></slot>
      <slot name="indicator"><ChevronDown class="h-3.5 w-3.5 shrink-0 text-ink-muted" /></slot>
    </SelectTrigger>

    <SelectPortal>
      <SelectContent
        position="popper"
        align="start"
        :side-offset="4"
        class="z-50 min-w-[var(--reka-select-trigger-width)] max-h-[260px] overflow-hidden rounded-md border border-edge-strong bg-surface-4 p-1 text-ink-primary"
      >
        <SelectViewport class="space-y-0.5">
          <SelectItem
            v-for="opt in options"
            :key="opt.value"
            :value="opt.value"
            :disabled="opt.disabled"
            :title="opt.label"
            class="relative flex items-center justify-between gap-2 rounded-sm px-2.5 py-1.5 text-[13px] leading-[20px] text-ink-secondary outline-none select-none data-[highlighted]:bg-surface-3 data-[highlighted]:text-ink-primary data-[state=checked]:bg-brand-gold-soft data-[state=checked]:text-ink-gold data-[disabled]:opacity-40 cursor-pointer"
          >
            <SelectItemText v-if="opt.prefix" class="min-w-0 flex-1">
              <span class="grid grid-cols-[7em_minmax(0,1fr)] items-center gap-3 text-left">
                <span class="truncate text-ink-gold">{{ opt.prefix }}</span>
                <span class="truncate">{{ opt.title }}</span>
              </span>
            </SelectItemText>
            <SelectItemText v-else class="truncate">{{ opt.label }}</SelectItemText>
            <SelectItemIndicator class="shrink-0 text-ink-gold">
              <Check class="h-3.5 w-3.5" />
            </SelectItemIndicator>
          </SelectItem>
        </SelectViewport>
      </SelectContent>
    </SelectPortal>
  </SelectRoot>
</template>
