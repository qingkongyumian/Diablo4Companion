<script setup lang="ts">
import { ref } from 'vue';
import { Flame } from 'lucide-vue-next';
import D4Inspect from './D4Inspect.vue';
import { AppButton } from '@/components/ui';
import type { ActiveSkillDto } from '@/api/types';

interface Props {
  skills: ActiveSkillDto[];
  compact?: boolean;
}

defineProps<Props>();

const failedIcons = ref<Record<string, string>>({});
</script>

<template>
  <div class="@container grid grid-cols-6 items-start gap-1.5" :class="{ 'mx-auto w-full': compact }">
    <D4Inspect
      v-for="(skill, idx) in skills" :key="`${skill.key}-${idx}`"
      :name="skill.name" :subtitle="`主动技能 · 等级 ${skill.rank}`" :icon-url="skill.iconUrl" side="bottom"
    >
      <template #default="{ pin }">
        <AppButton
          variant="ghost" :aria-label="skill.name"
          class="h-auto min-w-0 flex-col gap-1 p-0.5"
          :class="!compact ? 'd4-skill-slot-frame p-1.5' : ''"
          @click="pin"
        >
          <span class="relative flex aspect-square w-full max-w-12 items-center justify-center overflow-hidden rounded-sm border border-edge-gold-bright/80 bg-surface-1">
            <img
              v-if="skill.iconUrl && failedIcons[skill.key] !== skill.iconUrl" :src="skill.iconUrl" alt=""
              class="h-full w-full object-cover" @error="failedIcons[skill.key] = skill.iconUrl"
            />
            <Flame v-else class="h-5 w-5 text-ink-bronze" />
            <span class="absolute right-0.5 bottom-0.5 rounded-sm bg-surface-0/90 px-1 text-[11px] font-semibold text-ink-gold">
              Lv.{{ skill.rank }}
            </span>
          </span>
          <span class="w-full truncate text-center text-[12px]">{{ skill.name }}</span>
          <span v-if="!compact" class="w-full truncate text-center text-[11px] text-ink-gold">{{ skill.primaryVariant }}</span>
        </AppButton>
      </template>
      <template #details>
        <p class="whitespace-pre-line">{{ skill.description || '来源未提供技能效果。' }}</p>
        <div v-for="(mod, mi) in skill.mods" :key="mi" class="border-t border-edge-subtle pt-2">
          <p :class="mod.isMajorVariant ? 'font-semibold text-ink-gold' : 'font-semibold text-status-info'">
            {{ mod.name }}<span v-if="mod.points"> · 已投入 {{ mod.points }} 点</span>
          </p>
          <p class="whitespace-pre-line text-ink-secondary">{{ mod.description || '来源未提供分支说明。' }}</p>
        </div>
      </template>
    </D4Inspect>
  </div>
</template>
