<script setup lang="ts">
import { ref } from 'vue';
import { useRouter } from 'vue-router';
import { ArrowRight, CheckCircle2, FolderOpen, RefreshCw, Terminal } from 'lucide-vue-next';
import { appApi } from '@/api/endpoints';
import { AppBadge, AppButton, AppCard, AppSkeleton } from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { useAppStore } from '@/stores/app';

const router = useRouter();
const appStore = useAppStore();
const toast = useToast();

const windowCheckInfo = ref<string>('尚未测试');

async function pingBootstrap() {
  const res = await appStore.loadBootstrap();
  if (res) {
    toast.success(`app.getBootstrap 响应正常 (${appStore.lastLatencyMs}ms)`);
  } else {
    toast.warning(`app.getBootstrap 调用失败：${appStore.error ?? '未知错误'}`);
  }
}

async function queryWindowState() {
  const state = await appStore.windowControl('getState');
  if (state) {
    windowCheckInfo.value = `max=${state.isMaximized}, topMost=${state.isTopMost}, ${state.width}×${state.height}`;
    toast.info(`窗口状态已同步 (${state.width}×${state.height})`);
  }
}

async function openLogsFolder() {
  try {
    await appApi.openPath('logs');
    toast.info('已请求打开 Logs 目录');
  } catch (err) {
    toast.warning(err instanceof Error ? err.message : String(err));
  }
}
</script>

<template>
  <div class="mx-auto max-w-[1320px] space-y-4 p-4">
    <!-- 顶部状态条 -->
    <AppCard variant="panel" class="flex flex-wrap items-center justify-between gap-3">
      <div class="space-y-1">
        <div class="flex items-center gap-2">
          <h1 class="text-[16px] leading-[22px] font-bold text-ink-primary">
            Phase 0 · WebView2 双壳与 JSON-RPC 2.0 工程底座
          </h1>
          <AppBadge tone="gold">Phase 0 就绪</AppBadge>
        </div>
        <p class="text-[13px] leading-[20px] text-ink-secondary">
          无边框 WindowChrome、双虚拟域名（app.d4c.local / assets.d4c.local）与 Design Tokens 单一真相源已接入。
        </p>
      </div>

      <div class="flex items-center gap-2">
        <AppButton variant="secondary" :loading="appStore.loading" @click="pingBootstrap">
          <RefreshCw class="h-3.5 w-3.5" />
          <span>复测 Bootstrap RPC</span>
        </AppButton>
        <AppButton variant="primary" @click="router.push('/__gallery')">
          <span>打开 /__gallery 组件画廊</span>
          <ArrowRight class="h-3.5 w-3.5" />
        </AppButton>
      </div>
    </AppCard>

    <!-- Bootstrap 遥测与虚拟域名状态 -->
    <div class="grid grid-cols-1 gap-4 lg:grid-cols-2">
      <AppCard variant="panel" class="space-y-3">
        <div class="flex items-center justify-between">
          <h2 class="text-[14px] leading-[20px] font-semibold text-ink-gold">
            app.getBootstrap 实时契约
          </h2>
          <AppBadge
            :tone="appStore.bootstrap ? 'success' : appStore.loading ? 'info' : 'danger'"
          >
            {{ appStore.bootstrap ? '已连接' : appStore.loading ? '连接中' : '未就绪' }}
          </AppBadge>
        </div>

        <div v-if="appStore.loading && !appStore.bootstrap" class="space-y-2">
          <AppSkeleton variant="row" />
          <AppSkeleton variant="row" />
          <AppSkeleton variant="row" />
        </div>

        <dl v-else-if="appStore.bootstrap" class="grid grid-cols-2 gap-2 text-[12px] leading-[18px] tabular-nums">
          <div class="rounded-sm border border-edge-subtle bg-surface-2 px-3 py-2">
            <dt class="text-ink-muted">宿主模式</dt>
            <dd class="mt-0.5 font-semibold text-ink-primary">
              {{ appStore.bootstrap.isWebViewHost ? 'WPF WebView2' : 'Browser Mock' }}
            </dd>
          </div>
          <div class="rounded-sm border border-edge-subtle bg-surface-2 px-3 py-2">
            <dt class="text-ink-muted">RPC 往返耗时</dt>
            <dd class="mt-0.5 font-semibold text-status-success">
              {{ appStore.lastLatencyMs ?? '—' }} ms
            </dd>
          </div>
          <div class="rounded-sm border border-edge-subtle bg-surface-2 px-3 py-2">
            <dt class="text-ink-muted">客户端版本 / WebView2</dt>
            <dd class="mt-0.5 truncate font-mono text-ink-primary">
              {{ appStore.bootstrap.appVersion }} · {{ appStore.bootstrap.webViewVersion }}
            </dd>
          </div>
          <div class="rounded-sm border border-edge-subtle bg-surface-2 px-3 py-2">
            <dt class="text-ink-muted">当前预设 ({{ appStore.bootstrap.presetCount }})</dt>
            <dd class="mt-0.5 truncate text-ink-gold">
              {{ appStore.bootstrap.activePreset || '未选择预设' }}
            </dd>
          </div>
        </dl>
      </AppCard>

      <AppCard variant="panel" class="space-y-3">
        <div class="flex items-center justify-between">
          <h2 class="text-[14px] leading-[20px] font-semibold text-ink-gold">
            虚拟域名与窗口控制探针
          </h2>
          <AppBadge tone="neutral">WindowChrome + NonClientRegion</AppBadge>
        </div>

        <div class="space-y-2 text-[12px] leading-[18px]">
          <div class="flex items-center justify-between rounded-sm border border-edge-subtle bg-surface-2 px-3 py-2">
            <span class="text-ink-muted">主应用域</span>
            <span class="font-mono text-ink-primary">
              {{ appStore.bootstrap?.virtualHosts.app ?? 'https://app.d4c.local' }}
            </span>
          </div>
          <div class="flex items-center justify-between rounded-sm border border-edge-subtle bg-surface-2 px-3 py-2">
            <span class="text-ink-muted">缓存贴图域</span>
            <span class="font-mono text-ink-primary">
              {{ appStore.bootstrap?.virtualHosts.assets ?? 'https://assets.d4c.local' }}
            </span>
          </div>
          <div class="flex items-center justify-between rounded-sm border border-edge-subtle bg-surface-2 px-3 py-2">
            <span class="text-ink-muted">窗口尺寸状态</span>
            <span class="font-mono tabular-nums text-status-info">{{ windowCheckInfo }}</span>
          </div>
        </div>

        <div class="flex flex-wrap items-center gap-2 pt-1">
          <AppButton variant="secondary" size="sm" @click="queryWindowState">
            <CheckCircle2 class="h-3.5 w-3.5" />
            <span>验证 app.windowControl</span>
          </AppButton>
          <AppButton variant="ghost" size="sm" @click="openLogsFolder">
            <FolderOpen class="h-3.5 w-3.5" />
            <span>打开 Logs 目录</span>
          </AppButton>
        </div>
      </AppCard>
    </div>

    <!-- 最近 RPC 事件流水 -->
    <AppCard variant="panel" class="space-y-2.5">
      <div class="flex items-center gap-2">
        <Terminal class="h-4 w-4 text-ink-bronze" />
        <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
          JSON-RPC 2.0 通信流水
        </h2>
      </div>
      <div class="space-y-1">
        <div
          v-for="ev in appStore.recentEvents"
          :key="ev.id"
          class="flex items-center justify-between gap-3 rounded-sm bg-surface-2 px-3 py-1.5 text-[12px] leading-[18px] tabular-nums"
        >
          <span class="font-mono text-ink-gold">{{ ev.event }}</span>
          <span class="min-w-0 flex-1 truncate text-ink-secondary">{{ ev.summary }}</span>
          <span class="shrink-0 font-mono text-ink-muted">{{ ev.timestamp }}</span>
        </div>
      </div>
    </AppCard>
  </div>
</template>
