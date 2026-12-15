<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue';
import { Search, X } from 'lucide-vue-next';
import { cn } from '@/lib/cn';

interface Props {
  modelValue?: string;
  placeholder?: string;
  shortcutHint?: string;
  debounceMs?: number;
  disabled?: boolean;
  class?: string;
}

const props = withDefaults(defineProps<Props>(), {
  modelValue: '',
  placeholder: '搜索词缀、构筑或组件...',
  shortcutHint: 'Ctrl+F',
  debounceMs: 120,
  disabled: false,
  class: undefined,
});

const emit = defineEmits<{
  'update:modelValue': [value: string];
  search: [value: string];
}>();

const localValue = ref(props.modelValue);
const inputEl = ref<HTMLInputElement | null>(null);
let debounceTimer: ReturnType<typeof setTimeout> | null = null;

watch(
  () => props.modelValue,
  (val) => {
    localValue.value = val;
  },
);

function handleInput(value: string) {
  localValue.value = value;
  emit('update:modelValue', value);

  if (debounceTimer) clearTimeout(debounceTimer);
  debounceTimer = setTimeout(() => {
    emit('search', value);
  }, props.debounceMs);
}

function clearSearch() {
  if (debounceTimer) clearTimeout(debounceTimer);
  localValue.value = '';
  emit('update:modelValue', '');
  emit('search', '');
  inputEl.value?.focus();
}

onBeforeUnmount(() => {
  if (debounceTimer) clearTimeout(debounceTimer);
});

defineExpose({
  focus: () => {
    inputEl.value?.focus();
    inputEl.value?.select();
  },
  clear: clearSearch,
});
</script>

<template>
  <div
    :class="
      cn(
        'flex h-[32px] items-center gap-2 rounded-md border border-edge-strong bg-surface-2 px-2.5 transition-[border-color] duration-120 ease-out focus-within:border-edge-gold',
        disabled && 'opacity-50 pointer-events-none',
        $props.class,
      )
    "
  >
    <Search class="h-3.5 w-3.5 shrink-0 text-ink-muted" />
    <input
      ref="inputEl"
      type="text"
      :value="localValue"
      :placeholder="placeholder"
      :disabled="disabled"
      class="min-w-0 flex-1 bg-transparent text-[13px] leading-[20px] text-ink-primary placeholder:text-ink-muted focus:outline-none"
      @input="handleInput(($event.target as HTMLInputElement).value)"
    />
    <button
      v-if="localValue.length > 0"
      type="button"
      aria-label="清空搜索"
      class="inline-flex h-5 w-5 items-center justify-center rounded-sm text-ink-muted hover:bg-surface-3 hover:text-ink-primary cursor-pointer"
      @click="clearSearch"
    >
      <X class="h-3.5 w-3.5" />
    </button>
    <kbd
      v-else-if="shortcutHint"
      class="rounded-sm border border-edge-subtle bg-surface-1 px-1.5 py-0.5 font-mono text-[11px] leading-[15px] text-ink-muted"
    >
      {{ shortcutHint }}
    </kbd>
  </div>
</template>
