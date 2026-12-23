<script setup lang="ts">
import { computed, ref } from 'vue';
import { Diamond, Sparkles } from 'lucide-vue-next';
import type { CharmSetDto, CharmsSectionDto } from '@/api/types';
import { AppButton, AppEmptyState } from '@/components/ui';
import D4Inspect from './D4Inspect.vue';

const props = defineProps<{ charms: CharmsSectionDto }>();
const failedIcons = ref(new Set<string>());

const slots = computed(() => [
  ...props.charms.items.map((item, index, items) => {
    const angle = index * 2 * Math.PI / items.length;
    return { item, x: 50 + 37 * Math.sin(angle), y: 50 - 37 * Math.cos(angle) };
  }),
  ...(props.charms.seal ? [{ item: props.charms.seal, x: 50, y: 50 }] : []),
]);

function setSubtitle(set: CharmSetDto) {
  return set.gearBonusCount
    ? `神符 ${set.charmCount} 件 · 装备附加 ${set.gearBonusCount} 件`
    : `已装备 ${set.equippedCount} 件`;
}
</script>

<template>
  <AppEmptyState v-if="!slots.length" description="此阶段未配置护身符。" />
  <div v-else>
    <div class="relative mx-auto aspect-square w-full max-w-[224px]">
      <div class="d4-horadric-altar orbit-art pointer-events-none absolute inset-0 opacity-65" />
      <svg viewBox="0 0 240 240" class="pointer-events-none absolute inset-0 w-full stroke-edge-gold/70" fill="none" aria-hidden="true">
        <circle cx="120" cy="120" r="89" />
        <path d="M120 31 197 76 197 164 120 209 43 164 43 76Z M120 31V209 M43 76 197 164 M43 164 197 76" />
      </svg>
      <D4Inspect
        v-for="({ item, x, y }, index) in slots" :key="`${item.key}-${index}`"
        :name="item.name" :icon-url="item.iconUrl"
        :subtitle="`${item.qualityLabel || '品质未提供'} · 物品强度 ${item.itemPower || '未提供'}`"
      >
        <template #default="{ pin }">
          <AppButton
            variant="secondary" :aria-label="item.name"
            class="absolute h-11 w-11 -translate-x-1/2 -translate-y-1/2 rounded-full border-edge-gold bg-surface-1 p-1.5"
            :class="item.isSeal ? 'h-14 w-14 border-2 border-edge-gold-bright' : ''"
            :style="{ left: x + '%', top: y + '%' }" @click="pin"
          >
            <img
              v-if="item.iconUrl && !failedIcons.has(item.iconUrl)" :key="item.iconUrl" :src="item.iconUrl" alt="" class="h-full w-full object-contain"
              @error="failedIcons.add(item.iconUrl)"
            />
            <Sparkles v-else class="h-4 w-4 text-ink-gold" />
          </AppButton>
        </template>
        <template #details>
          <ul v-if="item.affixes.length" class="space-y-1">
            <li v-for="(affix, i) in item.affixes" :key="i">{{ affix }}</li>
          </ul>
          <p v-else class="text-ink-secondary">此槽位未提供额外词缀。</p>
          <template v-for="set in charms.sets.filter(s => item.isSeal || (s.setKey && s.setKey === item.setKey))" :key="set.setName">
            <h4 class="font-semibold text-ink-gold">{{ set.setName }}</h4>
            <p v-for="bonus in set.bonuses" :key="bonus.required" :class="bonus.active ? 'text-status-success' : 'text-ink-secondary'">
              {{ bonus.required }} 件 · {{ bonus.active ? '已激活' : '未激活' }} · {{ bonus.description }}
            </p>
          </template>
        </template>
      </D4Inspect>
    </div>
    <div v-if="charms.sets.length" class="flex flex-wrap justify-center gap-2 pt-2">
      <D4Inspect
        v-for="set in charms.sets" :key="set.setName" :name="set.setName" :subtitle="setSubtitle(set)" side="top"
      >
        <template #default="{ pin }">
          <AppButton variant="ghost" size="sm" @click="pin">
            <Diamond class="h-4 w-4 text-ink-gold" />{{ set.setName }}
            <span class="text-ink-gold">{{ set.equippedCount }} 件</span>
          </AppButton>
        </template>
        <template #details>
          <p v-for="bonus in set.bonuses" :key="bonus.required" :class="bonus.active ? 'text-status-success' : 'text-ink-secondary'">
            {{ bonus.required }} 件 · {{ bonus.active ? '已激活' : '未激活' }} · {{ bonus.description }}
          </p>
        </template>
      </D4Inspect>
    </div>
  </div>
</template>

<style scoped>
.orbit-art {
  mask-image: radial-gradient(circle, var(--color-surface-0) 45%, transparent 72%);
}
</style>
