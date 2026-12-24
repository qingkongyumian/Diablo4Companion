<script setup lang="ts">
import { Ellipsis } from 'lucide-vue-next';
import { DropdownMenuContent, DropdownMenuItem, DropdownMenuPortal, DropdownMenuRoot, DropdownMenuTrigger } from 'reka-ui';
import { AppButton } from '@/components/ui';

defineProps<{
  label: string;
  actions: { label: string; run: () => void; danger?: boolean }[];
}>();
</script>

<template>
  <DropdownMenuRoot>
    <DropdownMenuTrigger as-child>
      <AppButton variant="icon" :tooltip="label"><Ellipsis class="h-4 w-4" /></AppButton>
    </DropdownMenuTrigger>
    <DropdownMenuPortal>
      <DropdownMenuContent align="end" :side-offset="4" class="z-50 min-w-36 rounded-md border border-edge-strong bg-surface-4 p-1">
        <DropdownMenuItem
          v-for="action in actions" :key="action.label"
          class="cursor-pointer rounded-sm px-3 py-2 text-[13px] outline-none data-[highlighted]:bg-surface-3"
          :class="action.danger ? 'text-status-danger' : 'text-ink-primary'"
          @select="action.run()"
        >
          {{ action.label }}
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenuPortal>
  </DropdownMenuRoot>
</template>
