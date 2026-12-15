import type { BuildSectionsDto, SlotDiagnosticDto } from '@/api/types';

export type SectionKey = keyof BuildSectionsDto;
export type ReviewBuffer = {
  manual: Partial<BuildSectionsDto>;
  drafts: Partial<Record<SectionKey, { source: string; text: string }>>;
};

export function mergeReview(current: string, incoming: string) {
  const lines = (raw: string) => raw.split(/\r?\n/).map(s => s.trim()).filter(Boolean);
  const existing = new Set(lines(current));
  const additions = [...new Set(lines(incoming))].filter(line => !existing.has(line));
  return { additions, merged: [...existing, ...additions].join('\n') };
}

export function needsReview(slot: SlotDiagnosticDto) {
  return !!slot.equippedItem && (slot.equippedItem.isPartial || slot.equippedItem.affixes.some(a => a.isLowConfidence));
}

export function ruleSlot(key: string) {
  return key.toLowerCase().replace(/^(ring|weapon)\d+$/, '$1');
}
