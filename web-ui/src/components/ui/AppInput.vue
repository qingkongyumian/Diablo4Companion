<script setup lang="ts">
import { ref } from 'vue';
import { cn } from '@/lib/cn';

interface Props {
  modelValue?: string;
  placeholder?: string;
  disabled?: boolean;
  type?: string;
  class?: string;
}

withDefaults(defineProps<Props>(), {
  modelValue: '',
  placeholder: '',
  disabled: false,
  type: 'text',
  class: undefined,
});

const emit = defineEmits<{
  'update:modelValue': [value: string];
}>();

const inputEl = ref<HTMLInputElement | null>(null);

defineExpose({
  focus: () => inputEl.value?.focus(),
  select: () => inputEl.value?.select(),
});
</script>

<template>
  <input
    ref="inputEl"
    :type="type"
    :value="modelValue"
    :placeholder="placeholder"
    :disabled="disabled"
    :class="
      cn(
        'h-[32px] w-full rounded-md border border-edge-strong bg-surface-2 px-3 text-[13px] leading-[20px] text-ink-primary placeholder:text-ink-muted transition-[border-color] duration-120 ease-out focus:border-edge-gold focus:outline-none disabled:cursor-not-allowed disabled:opacity-50',
        $props.class,
      )
    "
    @input="emit('update:modelValue', ($event.target as HTMLInputElement).value)"
  />
</template>
