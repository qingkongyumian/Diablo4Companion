<script setup lang="ts">
import { computed, ref } from 'vue';
import { Flame, Sparkles } from 'lucide-vue-next';
import type { ExpertiseSectionDto, SkillsSectionDto } from '@/api/types';
import { D4SkillBar, D4SkillTile } from '@/components/d4';
import { AppBadge, AppButton, AppCard, AppEmptyState, AppSearchInput } from '@/components/ui';

interface Props {
  skills: SkillsSectionDto;
  expertise?: ExpertiseSectionDto | null;
}

const props = withDefaults(defineProps<Props>(), {
  expertise: null,
});

const expertiseImgFailed = ref<Record<string, boolean>>({});
const search = ref<InstanceType<typeof AppSearchInput> | null>(null);
const query = ref('');
const equippedOnly = ref(false);
const groups = computed(() => {
  const term = query.value.trim().toLowerCase();
  return props.skills.groups.map(group => ({
    category: group.category,
    skills: group.skills.filter(s => (!equippedOnly.value || s.isEquippedBar) &&
      [group.category, s.name, s.description, ...s.mods.flatMap(m => [m.name, m.description])]
        .some(text => text?.toLowerCase().includes(term))),
  })).filter(group => group.skills.length);
});
defineExpose({ focusSearch: () => search.value?.focus() });
</script>

<template>
  <div class="space-y-4">
    <!-- 单行 6 格主动动作条 -->
    <AppCard variant="panel" class="space-y-2.5">
      <header class="flex flex-wrap items-center justify-between gap-2">
        <div class="flex items-center gap-2">
          <h2 class="text-[14px] leading-[20px] font-semibold text-ink-gold">主动技能动作条</h2>
          <AppBadge tone="gold" size="sm">{{ skills.activeBar.length }} / 6 槽</AppBadge>
        </div>
        <span class="text-[12px] leading-[18px] text-ink-muted tabular-nums">
          总投入技能点 {{ skills.totalPoints }} · 悬停图标查看当前等级效果与已投入分支
        </span>
      </header>

      <D4SkillBar v-if="skills.activeBar.length > 0" :skills="skills.activeBar" />
      <AppEmptyState
        v-else
        title="暂无动作条技能"
        description="选择带有主动技能配置的构筑变体后自动显示。"
        :icon="Sparkles"
      />
    </AppCard>

    <!-- 职业专属机制 / 巫师双附魔槽 -->
    <AppCard v-if="expertise && expertise.items.length > 0" variant="panel" class="space-y-2.5">
      <header class="flex items-center justify-between">
        <h2 class="text-[14px] leading-[20px] font-semibold text-ink-gold">{{ expertise.title }}</h2>
        <AppBadge tone="gold" size="sm">{{ expertise.items.length }} 槽</AppBadge>
      </header>

      <div class="grid grid-cols-1 gap-3 md:grid-cols-2">
        <div
          v-for="item in expertise.items"
          :key="item.key"
          class="flex items-start gap-3 rounded-sm border border-edge-gold/55 bg-surface-2 p-3"
        >
          <div class="d4-skill-slot-frame flex h-12 w-12 shrink-0 items-center justify-center overflow-hidden rounded-sm">
            <img
              v-if="item.iconUrl && !expertiseImgFailed[item.key]"
              :src="item.iconUrl"
              :alt="item.name"
              class="h-full w-full object-cover"
              @error="expertiseImgFailed[item.key] = true"
            />
            <Flame v-else class="h-5 w-5 text-ink-gold" />
          </div>
          <div class="min-w-0 flex-1 space-y-1">
            <div class="flex items-center justify-between gap-2">
              <span class="truncate text-[14px] leading-[20px] font-semibold text-ink-primary">{{ item.name }}</span>
              <AppBadge tone="neutral" size="sm">{{ item.roleLabel }}</AppBadge>
            </div>
            <p v-if="item.description" class="text-[12px] leading-[18px] text-ink-secondary">
              {{ item.description }}
            </p>
          </div>
        </div>
      </div>
    </AppCard>

    <div class="flex items-center gap-2">
      <AppSearchInput ref="search" v-model="query" class="max-w-[360px] flex-1" placeholder="搜索技能、分支或效果" />
      <AppButton :aria-pressed="equippedOnly" :variant="equippedOnly ? 'secondary' : 'ghost'" @click="equippedOnly = !equippedOnly">
        {{ equippedOnly ? '显示全部技能' : '只看动作条' }}
      </AppButton>
      <span class="text-[12px] text-ink-muted">{{ groups.reduce((n, g) => n + g.skills.length, 0) }} 项</span>
    </div>
    <details v-if="Object.keys(skills.unknownAllocations ?? {}).length" class="rounded-sm border border-edge-subtle p-3 text-ink-secondary">
      <summary class="cursor-pointer">部分技能加点暂未匹配到目录</summary>
      <ul class="mt-2">
        <li v-for="(points, id) in skills.unknownAllocations" :key="id">{{ id }} · {{ points }} 点</li>
      </ul>
    </details>
    <AppEmptyState v-if="!groups.length" title="没有匹配的技能" description="清空关键词或切换到全部技能。" :icon="Sparkles" />
    <!-- 分组技能与被动加点矩阵 -->
    <div v-if="skills.groups.length > 0" class="space-y-4">
      <AppCard
        v-for="group in groups"
        :key="group.category"
        variant="panel"
        class="space-y-3"
      >
        <header class="flex items-center justify-between">
          <h3 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
            {{ group.category }}
          </h3>
          <AppBadge tone="neutral" size="sm">{{ group.skills.length }} 项</AppBadge>
        </header>

        <div class="grid grid-cols-1 gap-3 md:grid-cols-2 xl:grid-cols-3">
          <D4SkillTile
            v-for="skill in group.skills"
            :key="skill.id"
            :skill="skill"
          />
        </div>
      </AppCard>
    </div>
  </div>
</template>
