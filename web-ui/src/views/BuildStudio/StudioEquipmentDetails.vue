<script setup lang="ts">
import type { StudioSlotDto } from '@/api/types';
import { D4ItemTooltip } from '@/components/d4';
import { getSlotIconUrl } from '@/lib/staticAssets';

defineProps<{ equipment: StudioSlotDto }>();
</script>

<template>
  <D4ItemTooltip
    :name="equipment.itemName"
    :slot-name="`${equipment.slotDisplayName} · ${equipment.itemType}`"
    :rarity="equipment.rarity"
    :item-power="equipment.itemPower"
    :quality="equipment.quality"
    :base-stat-text="equipment.baseStatText"
    :drop-source="equipment.dropSource"
    :image-src="equipment.iconUrl"
    :fallback-icon-src="equipment.slotIconUrl || getSlotIconUrl(equipment.slotKey)"
    :sockets="equipment.sockets"
    :greater-count="equipment.affixes.filter(affix => affix.greater).length"
    :affixes="equipment.affixes"
    :aspect-name="equipment.aspectName"
    :aspect-description="equipment.aspectDescription"
    :aspect-icon-url="equipment.aspectIconUrl"
    :transfigured-text="equipment.transfiguredText || undefined"
    :horadric-text="equipment.horadricText || undefined"
    :flavor-text="equipment.flavorText"
    :live-gap-text="equipment.liveState === 'none' ? undefined : equipment.liveGapText"
  />
</template>
