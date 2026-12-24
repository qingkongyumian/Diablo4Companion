<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch, type Component } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import {
  Activity,
  BookOpen,
  Coins,
  Search,
  Compass,
  Eye,
  EyeOff,
  Filter,
  GitCompare,
  Minus,
  PanelLeftClose,
  PanelLeftOpen,
  RefreshCw,
  Settings,
  Sparkles,
  Square,
  Copy,
  Swords,
  Users,
  X,
} from 'lucide-vue-next';
import BossPartyDrawer from '@/components/tools/BossPartyDrawer.vue';
import CommandPaletteModal from '@/components/tools/CommandPaletteModal.vue';
import ItemCompareDrawer from '@/components/tools/ItemCompareDrawer.vue';
import RuneCraftDrawer from '@/components/tools/RuneCraftDrawer.vue';
import WorldEventRailStrip from '@/components/tools/WorldEventRailStrip.vue';
import { appApi, buildsApi } from '@/api/endpoints';
import { AppButton } from '@/components/ui';
import { useAppStore } from '@/stores/app';
import { useStudioStore } from '@/stores/studio';
import { useToolsStore } from '@/stores/tools';

const route = useRoute();
const router = useRouter();
let unbindBuildStarted: (() => void) | undefined;
const content = ref<HTMLElement | null>(null);
watch(() => route.path, () => {
  if (content.value) content.value.scrollTop = 0;
});
const appStore = useAppStore();
const toolsStore = useToolsStore();

const windowWidth = ref(typeof window !== 'undefined' ? window.innerWidth : 1400);

interface NavEntry {
  id: string;
  label: string;
  to: string;
  icon: Component;
}

const navItems: NavEntry[] = [
  { id: 'target-build', label: '目标构筑', to: '/', icon: Swords },
  { id: 'my-build', label: '我的构筑', to: '/my-build', icon: GitCompare },
  { id: 'hub', label: 'BD 大厅', to: '/hub', icon: Compass },
  { id: 'affixes', label: '词缀工作台', to: '/affixes', icon: Filter },
  { id: 'guide', label: '赛季指南', to: '/guide', icon: BookOpen },
  { id: 'telemetry', label: '刷图监控', to: '/telemetry', icon: Activity },
  { id: 'trade', label: '交易监控', to: '/trade', icon: Coins },
  { id: 'settings', label: '系统设置', to: '/settings', icon: Settings },
];

function isNavActive(to: string): boolean {
  if (to === '/') {
    return route.path === '/' && route.query.tab !== 'compare';
  }
  if (to === '/my-build') {
    return route.path === '/my-build' || (route.path === '/' && route.query.tab === 'compare');
  }
  return route.path === to;
}

const isAutoCompact = computed(() => windowWidth.value < 1280);
const compactExpanded = ref(false);
const isCollapsed = computed(() => isAutoCompact.value ? !compactExpanded.value : appStore.navCollapsed);
function toggleRail() {
  if (isAutoCompact.value) compactExpanded.value = !compactExpanded.value;
  else appStore.toggleNavCollapsed();
}

function handleResize() {
  windowWidth.value = window.innerWidth;
}

function handleKeyDown(e: KeyboardEvent) {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
    e.preventDefault();
    toolsStore.commandPaletteOpen = !toolsStore.commandPaletteOpen;
    return;
  }

  const target = e.target as HTMLElement | null;
  const tag = target?.tagName?.toLowerCase();
  if (tag === 'input' || tag === 'textarea' || tag === 'select' || target?.isContentEditable) {
    return;
  }

  if (e.key === '[' && !e.ctrlKey && !e.metaKey && !e.altKey) {
    e.preventDefault();
    toggleRail();
  }
}

async function handleTopbarDoubleClick(e: MouseEvent) {
  const target = e.target as HTMLElement | null;
  if (target?.closest('.d4c-no-drag')) return;
  await appStore.windowControl('toggleMaximize');
}

onMounted(() => {
  appStore.initHostListeners();
  unbindBuildStarted = buildsApi.onBuildStarted(async () => {
    if (route.path === '/' || route.path === '/my-build') {
      const studio = useStudioStore();
      await router.replace({ path: '/', query: { tab: 'overview' } });
      studio.activeTab = 'overview';
      await studio.initialize();
    } else {
      await router.push('/');
    }
    void appStore.loadBootstrap();
  });
  void appStore.loadBootstrap();
  toolsStore.startWorldEventClock();
  window.addEventListener('resize', handleResize);
  window.addEventListener('keydown', handleKeyDown);
});

onBeforeUnmount(() => {
  window.removeEventListener('resize', handleResize);
  window.removeEventListener('keydown', handleKeyDown);
  unbindBuildStarted?.();
  appStore.disposeHostListeners();
  toolsStore.stopWorldEventClock();
});
</script>

<template>
  <div class="flex h-screen w-screen flex-col overflow-hidden bg-surface-0 text-ink-primary">
    <!-- 44px 无边框顶栏 -->
    <header
      class="d4c-drag-region relative flex h-[44px] shrink-0 items-center justify-between border-b border-edge-subtle bg-surface-1 px-3 select-none"
      @dblclick="handleTopbarDoubleClick"
    >
      <div class="flex min-w-0 items-center gap-2.5">
        <Swords class="h-5 w-5 shrink-0 text-edge-gold-bright" aria-hidden="true" />
        <span class="whitespace-nowrap font-display text-[16px] font-bold text-edge-gold-bright">
          Diablo IV <span class="text-ink-primary">Companion</span>
        </span>

        <AppButton
          v-if="appStore.bootstrap?.updateInfo?.available"
          variant="secondary"
          size="sm"
          class="d4c-no-drag shrink-0 border-edge-gold bg-brand-gold-soft text-ink-gold"
          :tooltip="`发现新版本 ${appStore.bootstrap.updateInfo.latestTag}，点击打开发布页`"
          @click="appApi.openExternal(appStore.bootstrap.updateInfo.releaseUrl)"
        >
          发现更新
          <span class="hidden xl:inline">{{ appStore.bootstrap.updateInfo.latestTag }}</span>
        </AppButton>
      </div>

      <AppButton
        variant="secondary"
        size="sm"
        class="d4c-no-drag absolute left-1/2 w-[30%] -translate-x-1/2 justify-start border-edge-subtle text-ink-secondary"
        @click="toolsStore.commandPaletteOpen = true"
      >
        <Search class="h-4 w-4 shrink-0" />
        <span class="truncate">搜索构筑、工作区或工具</span>
        <kbd class="ml-auto shrink-0 rounded-sm border border-edge-strong px-1 text-[11px]">Ctrl K</kbd>
      </AppButton>

      <div class="d4c-no-drag flex shrink-0 items-center gap-1">
        <AppButton
          :variant="appStore.overlayState?.isEnabled ? 'secondary' : 'icon'"
          size="sm"
          :tooltip="appStore.overlayState?.isEnabled ? '游戏内识别浮层：运行中（点击暂停）' : '游戏内识别浮层：已暂停（点击开启）'"
          @click="appStore.toggleOverlay()"
        >
          <Eye v-if="appStore.overlayState?.isEnabled" class="h-3.5 w-3.5 text-status-success" />
          <EyeOff v-else class="h-3.5 w-3.5 text-ink-muted" />
          <span v-if="appStore.overlayState?.isEnabled" class="hidden xl:inline text-[11px] leading-[15px] text-status-success">
            识别中
          </span>
        </AppButton>

        <AppButton
          variant="icon"
          size="sm"
          tooltip="装备 A vs B 智能对比"
          @click="toolsStore.openDrawer('compare')"
        >
          <GitCompare class="h-3.5 w-3.5" />
        </AppButton>
        <AppButton
          variant="icon"
          size="sm"
          tooltip="4 人 Boss AA 车队条"
          @click="toolsStore.openDrawer('bossParty')"
        >
          <Users class="h-3.5 w-3.5" />
        </AppButton>
        <AppButton
          variant="icon"
          size="sm"
          tooltip="符文之语 3 合 1 扫描"
          @click="toolsStore.openDrawer('runes')"
        >
          <Sparkles class="h-3.5 w-3.5" />
        </AppButton>

        <AppButton
          variant="icon"
          size="sm"
          tooltip="刷新 app.getBootstrap"
          :loading="appStore.loading"
          @click="appStore.loadBootstrap()"
        >
          <RefreshCw class="h-3.5 w-3.5" />
        </AppButton>

        <span class="mx-1 h-4 w-px bg-edge-subtle" />

        <AppButton
          variant="icon"
          size="sm"
          tooltip="最小化"
          @click="appStore.windowControl('minimize')"
        >
          <Minus class="h-3.5 w-3.5" />
        </AppButton>
        <AppButton
          variant="icon"
          size="sm"
          :tooltip="appStore.isMaximized ? '还原窗口' : '最大化'"
          @click="appStore.windowControl('toggleMaximize')"
        >
          <Copy v-if="appStore.isMaximized" class="h-3.5 w-3.5" />
          <Square v-else class="h-3.5 w-3.5" />
        </AppButton>
        <AppButton
          variant="icon"
          size="sm"
          tooltip="关闭窗口"
          class="hover:bg-brand-crimson hover:text-ink-primary"
          @click="appStore.windowControl('close')"
        >
          <X class="h-3.5 w-3.5" />
        </AppButton>
      </div>
    </header>

    <!-- 主体双栏区 -->
    <div class="flex min-h-0 flex-1 overflow-hidden">
      <!-- 左侧导航轨：168px 展开 / 52px 折叠 -->
      <aside
        :class="
          isCollapsed
            ? 'w-[52px] shrink-0 border-r border-edge-subtle bg-surface-1 flex flex-col justify-between py-2 transition-[width] duration-160 ease-out'
            : 'w-[168px] shrink-0 border-r border-edge-subtle bg-surface-1 flex flex-col justify-between py-2 transition-[width] duration-160 ease-out'
        "
      >
        <nav class="min-h-0 space-y-1 overflow-y-auto px-1.5 pt-2" aria-label="工作区">
          <p v-if="!isCollapsed" class="px-3 pb-2 text-[12px] text-ink-muted">工作区</p>
          <template v-for="item in navItems" :key="item.id">
            <hr v-if="item.id === 'telemetry' || item.id === 'settings'" class="mx-2 my-3 border-edge-subtle [@media(max-height:660px)]:hidden" />
            <RouterLink
              :to="item.to"
              :aria-current="isNavActive(item.to) ? 'page' : undefined"
              :aria-label="item.label"
              :title="isCollapsed ? item.label : undefined"
              :class="[
                'flex w-full items-center gap-2.5 rounded-sm border px-2.5 py-2 text-[13px] leading-5 font-medium transition-colors duration-120 focus-visible:outline-edge-gold-bright',
                isNavActive(item.to)
                  ? 'border-edge-gold/60 bg-brand-gold-soft text-edge-gold-bright'
                  : 'border-transparent text-ink-secondary hover:bg-surface-3 hover:text-ink-primary',
                isCollapsed && 'justify-center px-0',
              ]"
            >
              <component :is="item.icon" class="h-4 w-4 shrink-0" />
              <span v-if="!isCollapsed" class="truncate">{{ item.label }}</span>
            </RouterLink>
          </template>
        </nav>

        <div class="space-y-2 border-t border-edge-subtle px-1.5 pt-2">
          <WorldEventRailStrip :collapsed="isCollapsed" />

          <div :class="['flex', isCollapsed ? 'justify-center' : 'justify-end px-1']">
            <AppButton
              variant="icon"
              size="sm"
              :tooltip="isCollapsed ? '展开导航轨 ([)' : '折叠导航轨 ([)'"
              @click="toggleRail()"
            >
              <PanelLeftOpen v-if="isCollapsed" class="h-4 w-4" />
              <PanelLeftClose v-else class="h-4 w-4" />
            </AppButton>
          </div>
        </div>
      </aside>

      <!-- 右侧内容区 -->
      <main ref="content" class="h-full min-w-0 flex-1 overflow-x-hidden overflow-y-auto bg-surface-0 workspace">
        <slot />
      </main>
    </div>

    <CommandPaletteModal />
    <ItemCompareDrawer />
    <BossPartyDrawer />
    <RuneCraftDrawer />
  </div>
</template>

<style scoped>
.workspace {
  background-image: radial-gradient(ellipse at 24% 0%, color-mix(in srgb, var(--color-edge-gold) 7%, transparent), transparent 60%);
}
</style>
