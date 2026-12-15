import js from '@eslint/js';
import globals from 'globals';
import pluginVue from 'eslint-plugin-vue';
import tseslint from 'typescript-eslint';
import vueParser from 'vue-eslint-parser';

const DEFAULT_PALETTE_REGEX =
  /\b(?:bg|text|border|ring|fill|stroke|from|via|to|outline|decoration|divide)-(?:slate|gray|zinc|neutral|stone|red|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|fuchsia|pink|rose|white|black)(?:-\d{2,3})?(?:\/\d+)?\b/g;

const ARBITRARY_COLOR_REGEX =
  /\b(?:bg|text|border|ring|fill|stroke|from|via|to|outline|decoration|accent|caret|divide|shadow)-\[(?:#|rgb|hsl)[^\]]+\]/gi;

const RAW_FUNC_COLOR_REGEX = /\b(?:rgba?|hsla?)\([^)]*\)/gi;

const SUB_11PX_CLASS_REGEX = /\btext-\[(?:[0-9]|10)(?:\.\d+)?px\]/gi;
const SUB_11PX_STYLE_REGEX = /font-size\s*:\s*(?:[0-9]|10)(?:\.\d+)?px/gi;
const STYLE_BLOCK_REGEX = /<style\b[^>]*>([\s\S]*?)<\/style>/gi;
const HEX_COLOR_REGEX = /#(?:[0-9a-fA-F]{3,8})\b/g;
const DIRECT_WEBVIEW_REGEX = /\b(?:window\.chrome|chrome\.webview)\b/g;

function normalizePath(filename) {
  return filename.replaceAll('\\', '/');
}

function reportMatches(context, regex, message, sourceText = context.sourceCode.text, offset = 0) {
  regex.lastIndex = 0;
  let match;
  while ((match = regex.exec(sourceText)) !== null) {
    const loc = context.sourceCode.getLocFromIndex(offset + match.index);
    context.report({
      loc: { start: loc, end: loc },
      message: `${message} (${match[0]})`,
    });
  }
}

const d4cDesignSystemPlugin = {
  rules: {
    'no-arbitrary-color': {
      meta: { type: 'problem', schema: [] },
      create(context) {
        return {
          Program() {
            const path = normalizePath(context.filename);
            if (!path.includes('/src/')) return;
            reportMatches(
              context,
              ARBITRARY_COLOR_REGEX,
              'Design System Gate: arbitrary hex/rgb/hsl Tailwind color class is forbidden; use tokens.css semantic tokens',
            );
            reportMatches(
              context,
              DEFAULT_PALETTE_REGEX,
              'Design System Gate: default Tailwind color palette is forbidden; use tokens.css semantic tokens',
            );
            reportMatches(
              context,
              RAW_FUNC_COLOR_REGEX,
              'Design System Gate: raw rgb()/hsl() color is forbidden; use var(--color-*) tokens',
            );
          },
        };
      },
    },
    'no-sub-11px-font': {
      meta: { type: 'problem', schema: [] },
      create(context) {
        return {
          Program() {
            const path = normalizePath(context.filename);
            if (!path.includes('/src/')) return;
            reportMatches(
              context,
              SUB_11PX_CLASS_REGEX,
              'Design System Gate: font sizes below 11px are forbidden for Chinese legibility',
            );
            reportMatches(
              context,
              SUB_11PX_STYLE_REGEX,
              'Design System Gate: font-size below 11px is forbidden',
            );
          },
        };
      },
    },
    'no-raw-style-color': {
      meta: { type: 'problem', schema: [] },
      create(context) {
        return {
          Program() {
            const path = normalizePath(context.filename);
            if (!path.endsWith('.vue')) return;
            const fullText = context.sourceCode.text;
            STYLE_BLOCK_REGEX.lastIndex = 0;
            let block;
            while ((block = STYLE_BLOCK_REGEX.exec(fullText)) !== null) {
              const blockContent = block[1];
              const contentOffset = block.index + block[0].indexOf(blockContent);
              reportMatches(
                context,
                HEX_COLOR_REGEX,
                'Design System Gate: raw hex color inside <style> is forbidden; use var(--color-*)',
                blockContent,
                contentOffset,
              );
              reportMatches(
                context,
                RAW_FUNC_COLOR_REGEX,
                'Design System Gate: raw rgb()/hsl() inside <style> is forbidden; use var(--color-*)',
                blockContent,
                contentOffset,
              );
            }
          },
        };
      },
    },
    'no-direct-webview': {
      meta: { type: 'problem', schema: [] },
      create(context) {
        return {
          Program() {
            const path = normalizePath(context.filename);
            if (!path.includes('/src/') || path.endsWith('/src/api/transport.ts')) return;
            reportMatches(
              context,
              DIRECT_WEBVIEW_REGEX,
              'Architecture Gate: direct window.chrome.webview access is restricted to src/api/transport.ts',
            );
          },
        };
      },
    },
  },
};

export default [
  {
    ignores: ['dist/**', 'node_modules/**', '../D4Companion/WebUI/**'],
  },
  js.configs.recommended,
  ...tseslint.configs.recommended,
  ...pluginVue.configs['flat/recommended'],
  {
    files: ['**/*.{ts,vue}'],
    languageOptions: {
      parser: vueParser,
      parserOptions: {
        parser: tseslint.parser,
        extraFileExtensions: ['.vue'],
        sourceType: 'module',
      },
      globals: {
        ...globals.browser,
        ...globals.node,
      },
    },
    plugins: {
      d4c: d4cDesignSystemPlugin,
    },
    rules: {
      'vue/multi-word-component-names': 'off',
      'vue/max-attributes-per-line': 'off',
      'vue/singleline-html-element-content-newline': 'off',
      'vue/html-self-closing': 'off',
      'd4c/no-arbitrary-color': 'error',
      'd4c/no-sub-11px-font': 'error',
      'd4c/no-raw-style-color': 'error',
      'd4c/no-direct-webview': 'error',
    },
  },
];
