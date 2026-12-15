export interface ThemePalette {
  surface0: string;
  surface1: string;
  surface2: string;
  surface3: string;
  surface4: string;
  edgeSubtle: string;
  edgeStrong: string;
  edgeGold: string;
  edgeGoldBright: string;
  inkPrimary: string;
  inkSecondary: string;
  inkMuted: string;
  inkGold: string;
  inkBronze: string;
  brandCrimson: string;
  statusSuccess: string;
  statusInfo: string;
  statusWarning: string;
  statusDanger: string;
  rarityMagic: string;
  rarityRare: string;
  rarityLegendary: string;
  rarityUnique: string;
  rarityMythic: string;
  d4Greater: string;
}

function readToken(style: CSSStyleDeclaration | null, tokenName: string): string {
  const val = style?.getPropertyValue(tokenName)?.trim();
  return val || '';
}

export function getThemePalette(): ThemePalette {
  const style =
    typeof window !== 'undefined' && typeof document !== 'undefined'
      ? window.getComputedStyle(document.documentElement)
      : null;

  return {
    surface0: readToken(style, '--color-surface-0') || 'Canvas',
    surface1: readToken(style, '--color-surface-1') || 'Canvas',
    surface2: readToken(style, '--color-surface-2') || 'Canvas',
    surface3: readToken(style, '--color-surface-3') || 'Canvas',
    surface4: readToken(style, '--color-surface-4') || 'Canvas',
    edgeSubtle: readToken(style, '--color-edge-subtle') || 'GrayText',
    edgeStrong: readToken(style, '--color-edge-strong') || 'GrayText',
    edgeGold: readToken(style, '--color-edge-gold') || 'Highlight',
    edgeGoldBright: readToken(style, '--color-edge-gold-bright') || 'Highlight',
    inkPrimary: readToken(style, '--color-ink-primary') || 'CanvasText',
    inkSecondary: readToken(style, '--color-ink-secondary') || 'GrayText',
    inkMuted: readToken(style, '--color-ink-muted') || 'GrayText',
    inkGold: readToken(style, '--color-ink-gold') || 'Highlight',
    inkBronze: readToken(style, '--color-ink-bronze') || 'Highlight',
    brandCrimson: readToken(style, '--color-brand-crimson') || 'Mark',
    statusSuccess: readToken(style, '--color-status-success') || 'Highlight',
    statusInfo: readToken(style, '--color-status-info') || 'Highlight',
    statusWarning: readToken(style, '--color-status-warning') || 'Highlight',
    statusDanger: readToken(style, '--color-status-danger') || 'Mark',
    rarityMagic: readToken(style, '--color-rarity-magic') || 'Highlight',
    rarityRare: readToken(style, '--color-rarity-rare') || 'Highlight',
    rarityLegendary: readToken(style, '--color-rarity-legendary') || 'Highlight',
    rarityUnique: readToken(style, '--color-rarity-unique') || 'Highlight',
    rarityMythic: readToken(style, '--color-rarity-mythic') || 'Highlight',
    d4Greater: readToken(style, '--color-d4-greater') || 'Mark',
  };
}
