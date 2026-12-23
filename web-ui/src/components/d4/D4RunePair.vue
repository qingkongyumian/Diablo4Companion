<script setup lang="ts">
import { ref, watch } from 'vue';
import { ArrowRight, ChevronRight } from 'lucide-vue-next';
import D4Inspect from './D4Inspect.vue';
import { AppButton } from '@/components/ui';
import { getStaticIconUrl } from '@/lib/staticAssets';

interface Props {
  ritualName: string;
  ritualTrigger: string;
  ritualIconUrl?: string;
  invocationName: string;
  invocationEffect: string;
  invocationIconUrl?: string;
}

const props = defineProps<Props>();

const ritualFailed = ref(false);
const invocationFailed = ref(false);
watch(() => props.ritualIconUrl, () => { ritualFailed.value = false; });
watch(() => props.invocationIconUrl, () => { invocationFailed.value = false; });
</script>

<template>
  <D4Inspect :name="`${ritualName} · ${invocationName}`" subtitle="符文之语" :icon-url="ritualIconUrl" side="top">
    <template #default="{ pin }">
      <AppButton variant="ghost" class="h-10 w-full min-w-0 justify-start gap-2 px-2 text-left" @click="pin">
        <img
          :src="!ritualFailed && ritualIconUrl ? ritualIconUrl : getStaticIconUrl('rune_condition.png')"
          alt="" class="h-7 w-7 shrink-0 object-contain"
          @error="ritualFailed = true"
        />
        <ArrowRight class="h-3.5 w-3.5 shrink-0 text-ink-secondary" />
        <img
          :src="!invocationFailed && invocationIconUrl ? invocationIconUrl : getStaticIconUrl('rune_effect.png')"
          alt="" class="h-7 w-7 shrink-0 object-contain"
          @error="invocationFailed = true"
        />
        <span class="min-w-0 flex-1 truncate text-ink-primary">{{ ritualName }} · {{ invocationName }}</span>
        <span class="hidden shrink-0 text-[12px] text-ink-secondary xl:inline">符文之语</span>
        <ChevronRight class="h-3.5 w-3.5 shrink-0 text-ink-secondary" />
      </AppButton>
    </template>
    <template #details>
      <h4 class="font-semibold text-ink-gold">仪式 · {{ ritualName }}</h4>
      <p class="whitespace-pre-line">{{ ritualTrigger || '来源未提供仪式条件。' }}</p>
      <h4 class="font-semibold text-rarity-mythic">祈愿 · {{ invocationName }}</h4>
      <p class="whitespace-pre-line">{{ invocationEffect || '来源未提供祈愿效果。' }}</p>
    </template>
  </D4Inspect>
</template>
