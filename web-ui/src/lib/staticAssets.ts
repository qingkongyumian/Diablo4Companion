export function getStaticIconUrl(fileName: string): string {
  const clean = fileName.replace(/^\/+/, '');
  return `https://static.d4c.local/${clean}`;
}

export function getClassIconUrl(classKeyOrShort?: string): string {
  const k = (classKeyOrShort ?? '').trim().toLowerCase();
  if (k.includes('barb') || k.includes('蛮')) return getStaticIconUrl('class_icon_barb.png');
  if (k.includes('druid') || k.includes('德')) return getStaticIconUrl('class_icon_druid.png');
  if (k.includes('necro') || k.includes('死')) return getStaticIconUrl('class_icon_necro.png');
  if (k.includes('paladin') || k.includes('圣')) return getStaticIconUrl('class_icon_paladin.png');
  if (k.includes('rogue') || k.includes('侠')) return getStaticIconUrl('class_icon_rogue.png');
  if (k.includes('spirit') || k.includes('灵')) return getStaticIconUrl('class_icon_spiritborn.png');
  if (k.includes('warlock') || k.includes('术')) return getStaticIconUrl('class_icon_warlock.png');
  return getStaticIconUrl('class_icon_sorc.png');
}

export function getSlotIconUrl(slotKey?: string): string {
  const k = (slotKey ?? '').trim().toLowerCase();
  switch (k) {
    case 'helm':
    case 'head':
      return getStaticIconUrl('head_icon.png');
    case 'chest':
    case 'torso':
      return getStaticIconUrl('torso_icon.png');
    case 'gloves':
    case 'hands':
      return getStaticIconUrl('hands_icon.png');
    case 'pants':
    case 'legs':
      return getStaticIconUrl('legs_icon.png');
    case 'boots':
    case 'feet':
      return getStaticIconUrl('feet_icon.png');
    case 'amulet':
    case 'neck':
      return getStaticIconUrl('neck_icon.png');
    case 'ring':
    case 'ring1':
    case 'ring2':
      return getStaticIconUrl('ring_icon.png');
    case 'offhand':
    case 'focus':
      return getStaticIconUrl('offhand_icon.png');
    case 'ranged':
    case 'bow':
      return getStaticIconUrl('ranged_icon.png');
    case 'charm':
      return getStaticIconUrl('seasonal_icon.png');
    case 'horadricseal':
      return getStaticIconUrl('aspect_seasonal.png');
    default:
      return getStaticIconUrl('mainhand_icon.png');
  }
}

export function getWebsiteIconUrl(source?: string): string {
  const s = (source ?? '').trim().toLowerCase();
  if (s.includes('d2core') || s.includes('暗黑核')) return getStaticIconUrl('website_icon_d2core.png');
  if (s.includes('d4builds')) return getStaticIconUrl('website_icon_d4builds.png');
  if (s.includes('maxroll')) return getStaticIconUrl('website_icon_maxroll.png');
  if (s.includes('mobalytics')) return getStaticIconUrl('website_icon_mobalytics.png');
  if (s.includes('infinity')) return getStaticIconUrl('website_icon_infinitybuilds.png');
  return getStaticIconUrl('website_icon_d2core.png');
}

export function getCategoryIconUrl(category: string): string {
  switch (category) {
    case 'affix':
      return getStaticIconUrl('mainhand_icon.png');
    case 'aspect':
      return getStaticIconUrl('aspect_icon.png');
    case 'unique':
      return getStaticIconUrl('unique_icon.png');
    case 'sigil':
      return getStaticIconUrl('sigil_icon.png');
    case 'rune':
      return getStaticIconUrl('rune_icon.png');
    default:
      return getStaticIconUrl('aspect_icon.png');
  }
}

export function getRuneTypeIconUrl(runeType?: string): string {
  return (runeType ?? '').toLowerCase().includes('condition')
    ? getStaticIconUrl('rune_condition.png')
    : getStaticIconUrl('rune_effect.png');
}
