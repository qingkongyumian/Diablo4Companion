<script setup lang="ts">
import { TooltipProvider } from 'reka-ui';
import { AppToast } from '@/components/ui';
import AppShell from '@/layouts/AppShell.vue';
</script>

<template>
  <TooltipProvider :delay-duration="120">
    <AppShell>
      <router-view />
    </AppShell>
    <AppToast />
  </TooltipProvider>
</template>
