<script setup lang="ts">
import { ref } from 'vue';
import { Flame } from 'lucide-vue-next';
import {
  TooltipContent,
  TooltipPortal,
  TooltipRoot,
  TooltipTrigger,
} from 'reka-ui';
import type { ActiveSkillDto } from '@/api/types';
import { AppBadge } from '@/components/ui';

interface Props {
  skills: ActiveSkillDto[];
  compact?: boolean;
}

defineProps<Props>();

const failedIcons = ref<Record<string, boolean>>({});
</script>

<template>
  <div class="@container grid grid-cols-6 items-start gap-1.5" :class="{ 'mx-auto max-w-[318px]': compact }">
    <TooltipRoot
      v-for="(skill, idx) in skills"
      :key="`${skill.key}-${idx}`"
      :delay-duration="120"
    >
      <TooltipTrigger as-child>
        <div
          tabindex="0"
          :aria-label="skill.name"
          :class="compact ? 'cursor-pointer rounded-sm hover:ring-1 hover:ring-edge-gold-bright' : 'd4-skill-slot-frame flex min-w-0 flex-col items-center gap-1 rounded-sm p-1.5 @[840px]:flex-row @[840px]:gap-2 transition-colors duration-120 hover:border-edge-gold-bright cursor-pointer'"
        >
          <div
            class="relative flex h-[48px] w-[48px] shrink-0 items-center justify-center overflow-hidden rounded-sm border border-edge-gold-bright/80 bg-surface-1"
          >
            <img
              v-if="skill.iconUrl && !failedIcons[skill.key]"
              :src="skill.iconUrl"
              :alt="skill.name"
              class="h-full w-full object-cover"
              @error="failedIcons[skill.key] = true"
            />
            <Flame v-else class="h-5 w-5 text-ink-bronze" />
            <span
              class="absolute right-0.5 bottom-0.5 rounded-sm bg-surface-0/90 px-1 text-[11px] leading-[15px] font-semibold tabular-nums text-ink-gold"
            >
              Lv.{{ skill.rank }}
            </span>
          </div>

          <div v-if="!compact" class="w-full min-w-0 flex-1 space-y-0.5 text-center @[840px]:text-left">
            <p class="truncate text-[13px] leading-[18px] font-semibold text-ink-primary">
              {{ skill.name }}
            </p>
            <p class="truncate text-[11px] leading-[15px] text-ink-gold">
              {{ skill.primaryVariant }}
            </p>
          </div>
        </div>
      </TooltipTrigger>

      <TooltipPortal>
        <TooltipContent
          side="bottom"
          :side-offset="8"
          class="z-50 p-3"
        >
          <article class="d4-tooltip-card d4-tooltip-card--legendary w-[340px] max-w-full space-y-2 text-ink-primary">
            <div class="flex items-center justify-between gap-2">
              <span class="text-[16px] leading-[22px] font-bold text-ink-gold">{{ skill.name }}</span>
              <AppBadge tone="gold" size="sm">等级 {{ skill.rank }}</AppBadge>
            </div>
            <div class="d4-ornate-divider">
              <span class="d4-ornate-divider__left" />
              <span class="d4-ornate-divider__right" />
              <span class="d4-ornate-divider__center" />
            </div>
            <p v-if="skill.description" class="text-[13px] leading-[19px] text-ink-primary">
              {{ skill.description }}
            </p>
            <div v-if="skill.mods.length > 0" class="space-y-1.5 border-t border-edge-subtle/70 pt-2">
              <div v-for="(mod, mi) in skill.mods" :key="mi" class="text-[12px] leading-[18px]">
                <span :class="mod.isMajorVariant ? 'font-semibold text-ink-gold' : 'font-semibold text-status-info'">
                  【{{ mod.name }}】
                </span>
                <span v-if="mod.description" class="text-ink-secondary">{{ mod.description }}</span>
              </div>
            </div>
          </article>
        </TooltipContent>
      </TooltipPortal>
    </TooltipRoot>
  </div>
</template>
