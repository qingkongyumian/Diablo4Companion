<script setup lang="ts">
import { ref } from 'vue';
import { Sparkles } from 'lucide-vue-next';
import type { SkillNodeDto } from '@/api/types';
import { AppBadge } from '@/components/ui';
import { cn } from '@/lib/cn';

interface Props {
  skill: SkillNodeDto;
}

defineProps<Props>();

const iconFailed = ref(false);
</script>

<template>
  <article
    :class="
      cn(
        'flex flex-col gap-2 rounded-md border p-3',
        skill.isEquippedBar
          ? 'border-edge-gold bg-surface-2'
          : 'border-edge-subtle bg-surface-2',
      )
    "
  >
    <header class="flex items-start justify-between gap-2.5">
      <div class="flex min-w-0 items-center gap-2.5">
        <div
          class="flex h-9 w-9 shrink-0 items-center justify-center overflow-hidden rounded-sm border border-edge-strong bg-surface-1"
        >
          <img
            v-if="skill.iconUrl && !iconFailed"
            :src="skill.iconUrl"
            :alt="skill.name"
            class="h-full w-full object-cover"
            @error="iconFailed = true"
          />
          <Sparkles v-else class="h-4 w-4 text-ink-bronze" />
        </div>

        <div class="min-w-0">
          <h4 class="truncate text-[13px] leading-[20px] font-semibold text-ink-primary">
            {{ skill.name }}
          </h4>
          <p class="text-[11px] leading-[15px] text-ink-muted">
            {{ skill.isActiveSkill ? '主动技能' : '被动天赋' }}
          </p>
        </div>
      </div>

      <div class="flex shrink-0 items-center gap-1.5">
        <AppBadge v-if="skill.isEquippedBar" tone="gold" size="sm">动作条</AppBadge>
        <AppBadge tone="neutral" size="sm">{{ skill.rank }} 点</AppBadge>
      </div>
    </header>

    <p v-if="skill.description" class="text-[12px] leading-[18px] text-ink-secondary">
      {{ skill.description }}
    </p>

    <div v-if="skill.mods.length > 0" class="flex flex-wrap gap-1.5 pt-0.5">
      <span
        v-for="(mod, idx) in skill.mods"
        :key="idx"
        :title="mod.description"
        :class="
          cn(
            'rounded-sm border px-2 py-0.5 text-[11px] leading-[15px] font-medium',
            mod.isMajorVariant
              ? 'border-edge-gold bg-brand-gold-soft text-ink-gold'
              : 'border-status-info/40 bg-status-info/10 text-status-info',
          )
        "
      >
        {{ mod.name }}
      </span>
    </div>
  </article>
</template>
