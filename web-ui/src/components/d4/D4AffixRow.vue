<script setup lang="ts">
import { computed } from 'vue';
import { Check } from 'lucide-vue-next';
import { cn } from '@/lib/cn';

interface Props {
  label: string;
  value?: string | null;
  greater?: boolean;
  tempered?: boolean;
  masterworkTier?: 0 | 1 | 2 | 3;
  matched?: boolean;
  missing?: boolean;
  wrap?: boolean;
  variant?: 'default' | 'tooltip';
  class?: string;
}

const props = withDefaults(defineProps<Props>(), {
  value: undefined,
  greater: false,
  tempered: false,
  masterworkTier: 0,
  matched: false,
  missing: false,
  wrap: false,
  variant: 'default',
  class: undefined,
});

interface TextSegment {
  text: string;
  kind: 'text' | 'number' | 'range';
}

const segments = computed<TextSegment[]>(() => {
  const raw = props.label ?? '';
  if (props.variant !== 'tooltip' || !raw) {
    return [{ text: raw, kind: 'text' }];
  }

  const tokenRegex = /(\[[^\]]+\]%?|[+xX]?\d+(?:[.,]\d+)?%?)/g;
  const parts: TextSegment[] = [];
  let lastIndex = 0;
  let match: RegExpExecArray | null;

  while ((match = tokenRegex.exec(raw)) !== null) {
    if (match.index > lastIndex) {
      parts.push({ text: raw.slice(lastIndex, match.index), kind: 'text' });
    }
    const token = match[0];
    parts.push({
      text: token,
      kind: token.startsWith('[') ? 'range' : 'number',
    });
    lastIndex = match.index + token.length;
  }

  if (lastIndex < raw.length) {
    parts.push({ text: raw.slice(lastIndex), kind: 'text' });
  }
  return parts.length > 0 ? parts : [{ text: raw, kind: 'text' }];
});

function numberClass(): string {
  if (props.masterworkTier > 0) return 'font-semibold text-rarity-legendary';
  if (props.greater) return 'font-semibold text-ink-gold';
  return 'font-medium text-rarity-magic';
}
</script>

<template>
  <div
    :class="
      cn(
        'flex items-center justify-between gap-2 rounded-sm px-1.5 py-0.5 text-[13px] leading-[20px]',
        missing && variant !== 'tooltip' && 'bg-status-danger/8',
        $props.class,
      )
    "
  >
    <div class="flex min-w-0 items-start gap-2">
      <!-- 回火与太古可以同时存在 -->
      <span
        v-if="tempered"
        class="d4-bullet d4-bullet--tempered mt-[2px] text-[14px]"
        aria-label="回火词缀"
      />
      <!-- 2. 太古 + 精造暴击 -->
      <span
        v-if="greater && masterworkTier > 0"
        class="d4-bullet d4-bullet--greater-mw mt-[2px] text-[14px]"
        aria-label="太古精造词缀"
      />
      <!-- 3. 太古 8 角星芒 -->
      <span
        v-else-if="greater"
        class="d4-bullet d4-bullet--greater mt-[2px] text-[14px]"
        aria-label="太古词缀"
      />
      <!-- 4. 精造紫钻 -->
      <span
        v-else-if="!tempered && masterworkTier > 0"
        class="d4-bullet d4-bullet--masterwork mt-[2px] text-[14px]"
        aria-label="精造词缀"
      />
      <!-- 5. 悬浮卡菱形前缀 / 工作台圆点 -->
      <span
        v-else-if="!tempered && variant === 'tooltip'"
        class="d4-bullet d4-bullet--diamond mt-[2px] text-[14px]"
        aria-hidden="true"
      />
      <span
        v-else-if="!tempered"
        class="mt-[7px] inline-block h-1.5 w-1.5 shrink-0 rounded-full bg-ink-bronze"
      />

      <!-- 词缀正文 -->
      <span
        :class="
          cn(
            wrap ? 'leading-[20px] break-words' : 'truncate',
            variant === 'tooltip'
              ? 'text-ink-primary'
              : greater
                ? 'font-medium text-ink-primary'
                : tempered
                  ? 'text-d4-tempered'
                  : missing
                    ? 'text-status-danger'
                    : 'text-ink-secondary',
          )
        "
      >
        <template v-for="(seg, idx) in segments" :key="idx">
          <span v-if="seg.kind === 'number'" :class="numberClass()">{{ seg.text }}</span>
          <span v-else-if="seg.kind === 'range'" class="whitespace-nowrap text-ink-muted">{{ seg.text }}</span>
          <span v-else>{{ seg.text }}</span>
        </template>
      </span>
    </div>

    <div class="flex shrink-0 items-center gap-1.5 tabular-nums">
      <span
        v-if="masterworkTier > 0"
        :class="
          cn(
            'rounded-sm border px-1.5 text-[11px] leading-[15px] font-semibold',
            masterworkTier === 1 && 'border-d4-crit-1/50 bg-d4-crit-1/12 text-d4-crit-1',
            masterworkTier === 2 && 'border-d4-crit-2/50 bg-d4-crit-2/12 text-d4-crit-2',
            masterworkTier === 3 && 'border-d4-crit-3/60 bg-d4-crit-3/15 text-d4-crit-3',
          )
        "
      >
        精造×{{ masterworkTier }}
      </span>

      <span
        v-if="value"
        :class="
          cn(
            'text-[12px] leading-[18px] font-medium',
            masterworkTier > 0 ? 'text-rarity-legendary font-semibold' : greater ? 'text-ink-gold' : 'text-rarity-magic',
          )
        "
      >
        {{ value }}
      </span>

      <Check
        v-if="matched && variant !== 'tooltip'"
        class="h-3.5 w-3.5 shrink-0 text-status-success"
        aria-label="已命中"
      />
    </div>
  </div>
</template>
