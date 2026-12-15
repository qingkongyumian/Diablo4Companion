<script setup lang="ts">
import type { Component } from 'vue';
import { Inbox } from 'lucide-vue-next';
import AppButton from './AppButton.vue';

interface Props {
  title?: string;
  description: string;
  actionLabel?: string;
  icon?: Component;
}

withDefaults(defineProps<Props>(), {
  title: '暂无数据',
  actionLabel: undefined,
  icon: undefined,
});

const emit = defineEmits<{
  action: [];
}>();
</script>

<template>
  <div
    class="flex flex-col items-center justify-center gap-2.5 rounded-md border border-dashed border-edge-subtle bg-surface-1 px-6 py-8 text-center"
  >
    <div class="flex h-10 w-10 items-center justify-center rounded-full bg-surface-2 text-ink-muted">
      <component :is="icon ?? Inbox" class="h-5 w-5" />
    </div>
    <div class="space-y-1">
      <p class="text-[14px] leading-[20px] font-semibold text-ink-primary">{{ title }}</p>
      <p class="max-w-[360px] text-[12px] leading-[18px] text-ink-muted">{{ description }}</p>
    </div>
    <AppButton v-if="actionLabel" variant="secondary" size="sm" @click="emit('action')">
      {{ actionLabel }}
    </AppButton>
  </div>
</template>
