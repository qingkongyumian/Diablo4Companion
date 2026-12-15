<script setup lang="ts">
import DOMPurify from 'dompurify';
import { computed, ref } from 'vue';
import { BookOpen } from 'lucide-vue-next';
import { appApi } from '@/api/endpoints';
import type { GuideDataDto, SkillLookupDto } from '@/api/types';
import { AppBadge, AppCard, AppEmptyState } from '@/components/ui';

interface Props {
  guide: GuideDataDto;
  skillLookup: Record<string, SkillLookupDto>;
}

const props = defineProps<Props>();

const hoveredSkill = ref<{
  info: SkillLookupDto;
  x: number;
  y: number;
} | null>(null);

function escapeHtmlAttr(val: string): string {
  return val
    .replaceAll('&', '&amp;')
    .replaceAll('"', '&quot;')
    .replaceAll('<', '&lt;')
    .replaceAll('>', '&gt;');
}

function getPurifier(): typeof DOMPurify | null {
  if (typeof DOMPurify.sanitize === 'function' && DOMPurify.isSupported) {
    return DOMPurify;
  }
  if (typeof window !== 'undefined' && typeof DOMPurify === 'function') {
    const factory = DOMPurify as unknown as (w: Window) => typeof DOMPurify;
    const instance = factory(window);
    if (instance && typeof instance.sanitize === 'function' && instance.isSupported) {
      return instance;
    }
  }
  return null;
}

function stripDangerousFragments(html: string): string {
  return html
    .replace(/<\s*(script|style|iframe|object|embed)\b[^>]*>[\s\S]*?<\s*\/\s*\1\s*>/gi, '')
    .replace(/<\s*(script|style|iframe|object|embed)\b[^>]*\/?>/gi, '')
    .replace(/\s+on[a-z]+\s*=\s*(?:"[^"]*"|'[^']*'|[^\s>]+)/gi, '')
    .replace(/\bjavascript\s*:/gi, '');
}

function renderSafeHtml(rawHtml: string): string {
  const purifier = getPurifier();
  const sanitized = purifier
    ? purifier.sanitize(rawHtml, {
        FORBID_TAGS: ['script', 'style', 'iframe', 'object', 'embed'],
        FORBID_ATTR: ['style', 'onerror', 'onload', 'onclick'],
      })
    : rawHtml;
  const clean = stripDangerousFragments(sanitized);

  // Highlight [技能名] mentions when outside HTML tags
  return clean.replace(/\[([^\]<>]{1,24})\]/g, (full, inner: string) => {
    const trimmed = inner.trim();
    if (!trimmed || /^\d+%?x?$/i.test(trimmed)) return full;
    const hit = props.skillLookup[trimmed];
    if (!hit) {
      return `<span class="d4c-skill-mention" data-skill="${escapeHtmlAttr(trimmed)}">[${trimmed}]</span>`;
    }
    return `<button type="button" class="d4c-skill-mention" data-skill="${escapeHtmlAttr(trimmed)}">[${trimmed}]</button>`;
  });
}

const processedSections = computed(() =>
  props.guide.sections.map((s) => ({
    ...s,
    safeHtml: renderSafeHtml(s.htmlContent),
  })),
);

function handleContainerClick(e: MouseEvent) {
  const target = e.target as HTMLElement | null;
  const anchor = target?.closest('a') as HTMLAnchorElement | null;
  if (anchor && anchor.href) {
    e.preventDefault();
    void appApi.openExternal(anchor.href);
  }
}

function handleContainerMouseOver(e: MouseEvent) {
  const target = e.target as HTMLElement | null;
  const mention = target?.closest('.d4c-skill-mention') as HTMLElement | null;
  if (!mention) return;

  const skillName = mention.getAttribute('data-skill') || '';
  const info = props.skillLookup[skillName];
  if (!info) return;

  const rect = mention.getBoundingClientRect();
  hoveredSkill.value = {
    info,
    x: Math.min(window.innerWidth - 320, Math.max(16, rect.left)),
    y: Math.min(window.innerHeight - 180, rect.bottom + 8),
  };
}

function handleContainerMouseOut(e: MouseEvent) {
  const target = e.target as HTMLElement | null;
  if (target?.closest('.d4c-skill-mention')) {
    hoveredSkill.value = null;
  }
}
</script>

<template>
  <div v-if="processedSections.length === 0">
    <AppEmptyState
      title="暂无攻略说明"
      description="当前构筑未附带作者文字攻略，可浏览总览、技能与巅峰页签。"
      :icon="BookOpen"
    />
  </div>

  <div
    v-else
    class="space-y-4"
    @click="handleContainerClick"
    @mouseover="handleContainerMouseOver"
    @mouseout="handleContainerMouseOut"
  >
    <AppCard
      v-for="sec in processedSections"
      :key="sec.id"
      variant="panel"
      class="space-y-2.5"
    >
      <header class="flex items-center justify-between border-b border-edge-subtle pb-2">
        <h2 class="text-[14px] leading-[20px] font-semibold text-ink-gold">
          {{ sec.title }}
        </h2>
        <AppBadge tone="neutral" size="sm">
          {{ sec.scope === 'variant' ? '变体说明' : '构筑总纲' }}
        </AppBadge>
      </header>

      <!-- eslint-disable-next-line vue/no-v-html -->
      <div class="d4c-guide-prose" v-html="sec.safeHtml" />
    </AppCard>

    <Teleport to="body">
      <div
        v-if="hoveredSkill"
        :style="{ left: `${hoveredSkill.x}px`, top: `${hoveredSkill.y}px` }"
        class="pointer-events-none fixed z-50 w-[300px] space-y-1.5 rounded-md border border-edge-gold bg-surface-4 p-3 text-ink-primary"
      >
        <div class="flex items-center justify-between gap-2">
          <span class="text-[14px] leading-[20px] font-bold text-ink-gold">
            {{ hoveredSkill.info.name }}
          </span>
          <AppBadge tone="gold" size="sm">Lv.{{ hoveredSkill.info.rank }}</AppBadge>
        </div>
        <p class="text-[11px] leading-[15px] text-ink-muted">{{ hoveredSkill.info.category }}</p>
        <p class="text-[12px] leading-[18px] text-ink-secondary">
          {{ hoveredSkill.info.description }}
        </p>
      </div>
    </Teleport>
  </div>
</template>

<style scoped>
.d4c-guide-prose {
  overflow-wrap: anywhere;
  font-size: 13px;
  line-height: 22px;
  color: var(--color-ink-secondary);
}

.d4c-guide-prose :deep(p) {
  margin: 0 0 8px;
}

.d4c-guide-prose :deep(ul),
.d4c-guide-prose :deep(ol) {
  margin: 4px 0 10px;
  padding-left: 20px;
}

.d4c-guide-prose :deep(li) {
  margin-bottom: 4px;
}

.d4c-guide-prose :deep(hr) {
  margin: 10px 0;
  border: 0;
  border-top: 1px solid var(--color-edge-subtle);
}

.d4c-guide-prose :deep(a) {
  color: var(--color-status-info);
  text-decoration: underline;
}

.d4c-guide-prose :deep(.d4c-skill-mention) {
  display: inline-flex;
  align-items: center;
  margin: 0 2px;
  padding: 0 6px;
  border-radius: 4px;
  border: 1px solid var(--color-edge-gold);
  background-color: var(--color-brand-gold-soft);
  color: var(--color-ink-gold);
  font-size: 12px;
  line-height: 18px;
  font-weight: 600;
}
</style>
