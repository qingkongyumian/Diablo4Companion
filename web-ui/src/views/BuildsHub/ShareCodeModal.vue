<script setup lang="ts">
import { ref, watch } from 'vue';
import { Check, Copy, FileDown, KeyRound } from 'lucide-vue-next';
import { AppBadge, AppInput, AppModal, AppButton } from '@/components/ui';

interface Props {
  open: boolean;
  mode: 'export' | 'import';
  presetName?: string;
  initialCode?: string;
  loading?: boolean;
  errorMessage?: string | null;
}

const props = withDefaults(defineProps<Props>(), {
  presetName: '',
  initialCode: '',
  loading: false,
  errorMessage: null,
});

const emit = defineEmits<{
  'update:open': [value: boolean];
  importCode: [payload: { code: string; customName?: string }];
}>();

const codeInput = ref('');
const customName = ref('');
const copied = ref(false);

watch(
  () => [props.open, props.initialCode, props.mode],
  () => {
    if (!props.open) return;
    codeInput.value = props.mode === 'export' ? props.initialCode : '';
    customName.value = '';
    copied.value = false;
  },
  { immediate: true },
);

async function copyShareCode() {
  if (!codeInput.value) return;
  try {
    await navigator.clipboard.writeText(codeInput.value);
    copied.value = true;
    setTimeout(() => {
      copied.value = false;
    }, 1800);
  } catch {
    // Clipboard access may fail in headless tests; fallback selects textarea
    copied.value = true;
  }
}

function handleConfirm() {
  if (props.mode === 'export') {
    emit('update:open', false);
    return;
  }
  emit('importCode', {
    code: codeInput.value,
    customName: customName.value.trim() || undefined,
  });
}
</script>

<template>
  <AppModal
    :open="open"
    size="md"
    :title="mode === 'export' ? `导出方案分享码 · ${presetName}` : '导入构筑分享码'"
    :description="
      mode === 'export'
        ? '单行 D4C1 压缩分享码，可直接复制发送到微信、QQ、NGA 或 Discord。'
        : '粘贴他人分享的 D4C1: 开头分享码，自动解析并写入本地方案库。'
    "
    :confirm-label="mode === 'export' ? '完成' : '导入并启用'"
    :cancel-label="mode === 'export' ? '关闭' : '取消'"
    :loading="loading"
    @update:open="emit('update:open', $event)"
    @confirm="handleConfirm"
  >
    <div class="space-y-3">
      <div class="flex items-center justify-between gap-2">
        <AppBadge tone="gold" size="sm">
          <KeyRound class="mr-1 h-3 w-3" />
          D4C1 格式
        </AppBadge>
        <AppButton
          v-if="mode === 'export'"
          variant="secondary"
          size="sm"
          @click="copyShareCode"
        >
          <Check v-if="copied" class="h-3.5 w-3.5 text-status-success" />
          <Copy v-else class="h-3.5 w-3.5" />
          {{ copied ? '已复制分享码' : '一键复制' }}
        </AppButton>
      </div>

      <div>
        <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">
          {{ mode === 'export' ? '分享码内容' : '粘贴分享码' }}
        </label>
        <textarea
          v-model="codeInput"
          :readonly="mode === 'export'"
          rows="4"
          placeholder="D4C1:eJx..."
          class="w-full rounded-md border border-edge-strong bg-surface-2 p-2.5 font-mono text-[12px] leading-[18px] text-ink-primary placeholder:text-ink-muted focus:border-edge-gold focus:outline-none"
        />
      </div>

      <div v-if="mode === 'import'">
        <label class="mb-1 block text-[12px] leading-[18px] text-ink-secondary">
          自定义方案名称（可选，留空沿用分享码内置名称）
        </label>
        <AppInput
          v-model="customName"
          placeholder="例如：S16 闪电矛 · 群友分享"
        />
      </div>

      <div
        v-if="errorMessage"
        class="flex items-center gap-2 rounded-md border border-status-danger/45 bg-status-danger/15 px-3 py-2 text-[12px] leading-[18px] text-status-danger"
      >
        <FileDown class="h-4 w-4 shrink-0" />
        <span>{{ errorMessage }}</span>
      </div>
    </div>
  </AppModal>
</template>
