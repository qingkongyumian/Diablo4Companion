import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';

const ROOT_DIR = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const SRC_DIR = path.join(ROOT_DIR, 'src');

function collectFiles(dir: string, exts: string[]): string[] {
  if (!fs.existsSync(dir)) return [];
  const results: string[] = [];
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) {
      results.push(...collectFiles(full, exts));
    } else if (exts.some((ext) => entry.name.endsWith(ext))) {
      results.push(full);
    }
  }
  return results;
}

describe('Design System Gates (tokens.css + static checks)', () => {
  it('locks down Tailwind default palette and defines all required tokens in tokens.css', () => {
    const tokensPath = path.join(SRC_DIR, 'styles', 'tokens.css');
    const css = fs.readFileSync(tokensPath, 'utf-8');

    expect(css).toContain('--color-*: initial;');

    const requiredTokens = [
      '--color-surface-0:',
      '--color-surface-1:',
      '--color-surface-2:',
      '--color-surface-3:',
      '--color-surface-4:',
      '--color-edge-subtle:',
      '--color-edge-strong:',
      '--color-edge-gold:',
      '--color-edge-gold-bright:',
      '--color-ink-primary:',
      '--color-ink-secondary:',
      '--color-ink-muted:',
      '--color-ink-gold:',
      '--color-ink-bronze:',
      '--color-brand-crimson:',
      '--color-brand-crimson-hover:',
      '--color-brand-gold-soft:',
      '--color-status-success:',
      '--color-status-info:',
      '--color-status-warning:',
      '--color-status-danger:',
      '--color-rarity-common:',
      '--color-rarity-magic:',
      '--color-rarity-rare:',
      '--color-rarity-legendary:',
      '--color-rarity-unique:',
      '--color-rarity-mythic:',
      '--color-d4-greater:',
      '--color-d4-tempered:',
      '--color-d4-crit-1:',
      '--color-d4-crit-2:',
      '--color-d4-crit-3:',
      '--color-d4-transfigured:',
      '--color-class-sorcerer:',
      '--color-class-druid:',
      '--color-class-barbarian:',
      '--color-class-rogue:',
      '--color-class-necromancer:',
      '--color-class-spiritborn:',
      '--color-class-paladin:',
      '--color-class-warlock:',
    ];

    for (const token of requiredTokens) {
      expect(css).toContain(token);
    }
  });

  it('has zero hardcoded hex/rgb colors, default Tailwind colors, or <11px fonts in views/layouts/components', () => {
    const targetDirs = [
      path.join(SRC_DIR, 'views'),
      path.join(SRC_DIR, 'layouts'),
      path.join(SRC_DIR, 'components'),
    ];
    const files = targetDirs.flatMap((d) => collectFiles(d, ['.vue', '.ts']));
    expect(files.length).toBeGreaterThan(0);

    const hexRegex = /#(?:[0-9a-fA-F]{3,8})\b/g;
    const rgbRegex = /\b(?:rgba?|hsla?)\([^)]*\)/gi;
    const defaultPaletteRegex =
      /\b(?:bg|text|border|ring|fill|stroke|from|via|to)-(?:slate|gray|zinc|neutral|stone|red|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|fuchsia|pink|rose|white|black)(?:-\d{2,3})?(?:\/\d+)?\b/g;
    const sub11ClassRegex = /\btext-\[(?:[0-9]|10)(?:\.\d+)?px\]/gi;
    const sub11StyleRegex = /font-size\s*:\s*(?:[0-9]|10)(?:\.\d+)?px/gi;

    for (const file of files) {
      const content = fs.readFileSync(file, 'utf-8');
      const rel = path.relative(ROOT_DIR, file);
      expect(content.match(hexRegex), `Hardcoded hex in ${rel}`).toBeNull();
      expect(content.match(rgbRegex), `Hardcoded rgb/hsl in ${rel}`).toBeNull();
      expect(content.match(defaultPaletteRegex), `Default Tailwind palette in ${rel}`).toBeNull();
      expect(content.match(sub11ClassRegex), `Sub-11px class in ${rel}`).toBeNull();
      expect(content.match(sub11StyleRegex), `Sub-11px style in ${rel}`).toBeNull();
    }
  });

  it('forbids backdrop-blur in views and d4 components', () => {
    const files = [
      ...collectFiles(path.join(SRC_DIR, 'views'), ['.vue', '.ts']),
      ...collectFiles(path.join(SRC_DIR, 'components', 'd4'), ['.vue', '.ts']),
    ];
    for (const file of files) {
      const content = fs.readFileSync(file, 'utf-8');
      expect(content, `backdrop-blur found in ${file}`).not.toMatch(/backdrop-blur|backdrop-filter/i);
    }
  });

  it('requires every icon-only AppButton to specify tooltip', () => {
    const files = [
      ...collectFiles(path.join(SRC_DIR, 'views'), ['.vue']),
      ...collectFiles(path.join(SRC_DIR, 'layouts'), ['.vue']),
      ...collectFiles(path.join(SRC_DIR, 'components'), ['.vue']),
    ];
    const iconButtonTagRegex = /<AppButton\b[^>]*variant="icon"[^>]*>/g;

    for (const file of files) {
      const content = fs.readFileSync(file, 'utf-8');
      const matches = content.match(iconButtonTagRegex) ?? [];
      for (const tag of matches) {
        expect(tag, `Missing tooltip on icon AppButton in ${file}`).toMatch(/:?tooltip=/);
      }
    }
  });

  it('isolates window.chrome.webview strictly inside src/api/transport.ts', () => {
    const allFiles = collectFiles(SRC_DIR, ['.vue', '.ts']);
    for (const file of allFiles) {
      const normalized = file.replaceAll('\\', '/');
      if (normalized.endsWith('/src/api/transport.ts')) continue;
      const content = fs.readFileSync(file, 'utf-8');
      expect(content, `Direct webview access in ${normalized}`).not.toMatch(/chrome\.webview|window\.chrome/);
    }
  });
});
