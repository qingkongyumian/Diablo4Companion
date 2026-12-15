export type RuleColorKey = 'green' | 'gold' | 'cyan' | 'purple' | 'orange' | 'red';

export interface RuleColorOption {
  key: RuleColorKey;
  label: string;
  dotClass: string;
  badgeClass: string;
  slotActiveClass: string;
}

export const RULE_COLOR_OPTIONS: readonly RuleColorOption[] = [
  {
    key: 'green',
    label: '默认绿',
    dotClass: 'bg-status-success',
    badgeClass: 'border-status-success/45 bg-status-success/15 text-status-success',
    slotActiveClass: 'border-status-success bg-status-success/20 text-status-success',
  },
  {
    key: 'gold',
    label: '暗金',
    dotClass: 'bg-ink-gold',
    badgeClass: 'border-edge-gold bg-brand-gold-soft text-ink-gold',
    slotActiveClass: 'border-edge-gold bg-brand-gold-soft text-ink-gold',
  },
  {
    key: 'cyan',
    label: '回火蓝',
    dotClass: 'bg-d4-tempered',
    badgeClass: 'border-d4-tempered/45 bg-d4-tempered/15 text-d4-tempered',
    slotActiveClass: 'border-d4-tempered bg-d4-tempered/20 text-d4-tempered',
  },
  {
    key: 'purple',
    label: '秘术紫',
    dotClass: 'bg-rarity-mythic',
    badgeClass: 'border-rarity-mythic/45 bg-rarity-mythic/15 text-rarity-mythic',
    slotActiveClass: 'border-rarity-mythic bg-rarity-mythic/20 text-rarity-mythic',
  },
  {
    key: 'orange',
    label: '传奇橙',
    dotClass: 'bg-rarity-legendary',
    badgeClass: 'border-rarity-legendary/45 bg-rarity-legendary/15 text-rarity-legendary',
    slotActiveClass: 'border-rarity-legendary bg-rarity-legendary/20 text-rarity-legendary',
  },
  {
    key: 'red',
    label: '警戒红',
    dotClass: 'bg-status-danger',
    badgeClass: 'border-status-danger/45 bg-status-danger/15 text-status-danger',
    slotActiveClass: 'border-status-danger bg-status-danger/20 text-status-danger',
  },
] as const;

export function getRuleColorOption(key?: string): RuleColorOption {
  const normalized = (key ?? 'green').toLowerCase() as RuleColorKey;
  return RULE_COLOR_OPTIONS.find((item) => item.key === normalized) ?? RULE_COLOR_OPTIONS[0];
}

export interface ClassMetaDef {
  index: number;
  key: string;
  shortName: string;
  name: string;
  iconFile: string;
  dotClass: string;
  textClass: string;
  activeChipClass: string;
}

export const CLASS_META: readonly ClassMetaDef[] = [
  {
    index: 0,
    key: 'sorc',
    shortName: '巫',
    name: '巫师',
    iconFile: 'class_icon_sorc.png',
    dotClass: 'bg-class-sorcerer',
    textClass: 'text-class-sorcerer',
    activeChipClass: 'border-class-sorcerer bg-class-sorcerer/15 text-class-sorcerer',
  },
  {
    index: 1,
    key: 'druid',
    shortName: '德',
    name: '德鲁伊',
    iconFile: 'class_icon_druid.png',
    dotClass: 'bg-class-druid',
    textClass: 'text-class-druid',
    activeChipClass: 'border-class-druid bg-class-druid/15 text-class-druid',
  },
  {
    index: 2,
    key: 'barb',
    shortName: '蛮',
    name: '野蛮人',
    iconFile: 'class_icon_barb.png',
    dotClass: 'bg-class-barbarian',
    textClass: 'text-class-barbarian',
    activeChipClass: 'border-class-barbarian bg-class-barbarian/15 text-class-barbarian',
  },
  {
    index: 3,
    key: 'rogue',
    shortName: '侠',
    name: '游侠',
    iconFile: 'class_icon_rogue.png',
    dotClass: 'bg-class-rogue',
    textClass: 'text-class-rogue',
    activeChipClass: 'border-class-rogue bg-class-rogue/15 text-class-rogue',
  },
  {
    index: 4,
    key: 'necro',
    shortName: '死',
    name: '死灵法师',
    iconFile: 'class_icon_necro.png',
    dotClass: 'bg-class-necromancer',
    textClass: 'text-class-necromancer',
    activeChipClass: 'border-class-necromancer bg-class-necromancer/15 text-class-necromancer',
  },
  {
    index: 5,
    key: 'spiritborn',
    shortName: '灵',
    name: '魂灵师',
    iconFile: 'class_icon_spiritborn.png',
    dotClass: 'bg-class-spiritborn',
    textClass: 'text-class-spiritborn',
    activeChipClass: 'border-class-spiritborn bg-class-spiritborn/15 text-class-spiritborn',
  },
  {
    index: 6,
    key: 'paladin',
    shortName: '圣',
    name: '圣骑士',
    iconFile: 'class_icon_paladin.png',
    dotClass: 'bg-class-paladin',
    textClass: 'text-class-paladin',
    activeChipClass: 'border-class-paladin bg-class-paladin/15 text-class-paladin',
  },
  {
    index: 7,
    key: 'warlock',
    shortName: '术',
    name: '术士',
    iconFile: 'class_icon_warlock.png',
    dotClass: 'bg-class-warlock',
    textClass: 'text-class-warlock',
    activeChipClass: 'border-class-warlock bg-class-warlock/15 text-class-warlock',
  },
] as const;

export function getClassMetaByIndex(index: number): ClassMetaDef | undefined {
  return CLASS_META.find((item) => item.index === index);
}

export function getClassMetaByKey(classKey?: string): ClassMetaDef | undefined {
  const key = (classKey ?? '').toLowerCase();
  if (key === 'sorcerer') return CLASS_META[0];
  if (key === 'barbarian') return CLASS_META[2];
  if (key === 'necromancer') return CLASS_META[4];
  return CLASS_META.find((item) => item.key === key);
}
