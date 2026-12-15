<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, type Component } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import {
  Activity,
  BookOpen,
  Coins,
  Command,
  Compass,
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
import { AppBadge, AppButton } from '@/components/ui';
import { useAppStore } from '@/stores/app';
import { useToolsStore } from '@/stores/tools';

const router = useRouter();
const route = useRoute();
const appStore = useAppStore();
const toolsStore = useToolsStore();

const windowWidth = ref(typeof window !== 'undefined' ? window.innerWidth : 1400);

interface NavEntry {
  id: string;
  label: string;
  to: string;
  icon: Component;
  active: boolean;
  phase?: string;
}

const navItems: NavEntry[] = [
  { id: 'target-build', label: '目标构筑', to: '/', icon: Swords, active: true },
  { id: 'my-build', label: '我的构筑', to: '/my-build', icon: GitCompare, active: true },
  { id: 'hub', label: 'BD 大厅', to: '/hub', icon: Compass, active: true },
  { id: 'affixes', label: '词缀工作台', to: '/affixes', icon: Filter, active: true },
  { id: 'guide', label: 'S16 赛季指南', to: '/guide', icon: BookOpen, active: true },
  { id: 'telemetry', label: '刷图监控', to: '/telemetry', icon: Activity, active: true },
  { id: 'trade', label: '交易监控', to: '/trade', icon: Coins, active: true },
  { id: 'settings', label: '系统设置', to: '/settings', icon: Settings, active: true },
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
const isCollapsed = computed(() => isAutoCompact.value || appStore.navCollapsed);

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
    appStore.toggleNavCollapsed();
  }
}

async function handleTopbarDoubleClick(e: MouseEvent) {
  const target = e.target as HTMLElement | null;
  if (target?.closest('.d4c-no-drag')) return;
  await appStore.windowControl('toggleMaximize');
}

onMounted(() => {
  appStore.initHostListeners();
  void appStore.loadBootstrap();
  toolsStore.startWorldEventClock();
  window.addEventListener('resize', handleResize);
  window.addEventListener('keydown', handleKeyDown);
});

onBeforeUnmount(() => {
  window.removeEventListener('resize', handleResize);
  window.removeEventListener('keydown', handleKeyDown);
  appStore.disposeHostListeners();
  toolsStore.stopWorldEventClock();
});
</script>

<template>
  <div class="flex h-screen w-screen flex-col overflow-hidden bg-surface-0 text-ink-primary">
    <!-- 44px 无边框顶栏 -->
    <header
      class="d4c-drag-region flex h-[44px] shrink-0 items-center justify-between border-b border-edge-subtle bg-surface-1 px-3 select-none"
      @dblclick="handleTopbarDoubleClick"
    >
      <div class="flex min-w-0 items-center gap-2.5">
        <span
          class="flex h-5 w-5 shrink-0 items-center justify-center rounded-sm border border-edge-gold bg-brand-gold-soft text-[11px] leading-[15px] font-bold text-ink-gold"
        >
          ◆
        </span>
        <span class="truncate font-display text-[14px] leading-[20px] font-semibold text-ink-primary">
          Diablo IV Companion
        </span>

        <AppBadge
          tone="gold"
          size="sm"
          class="max-w-[280px] truncate"
        >
          目标 BD · {{ appStore.bootstrap?.activePreset || '未选择目标方案' }}
        </AppBadge>
      </div>

      <div class="d4c-no-drag flex shrink-0 items-center gap-1.5">
        <AppButton
          :variant="isNavActive('/') ? 'secondary' : 'ghost'"
          size="sm"
          class="hidden lg:inline-flex"
          @click="router.push('/')"
        >
          目标构筑
        </AppButton>
        <AppButton
          :variant="isNavActive('/my-build') ? 'secondary' : 'ghost'"
          size="sm"
          class="hidden lg:inline-flex"
          @click="router.push('/my-build')"
        >
          我的构筑
        </AppButton>
        <AppButton
          :variant="route.path === '/hub' ? 'secondary' : 'ghost'"
          size="sm"
          class="hidden lg:inline-flex"
          @click="router.push('/hub')"
        >
          BD 大厅
        </AppButton>
        <AppButton
          :variant="route.path === '/affixes' ? 'secondary' : 'ghost'"
          size="sm"
          class="hidden lg:inline-flex"
          @click="router.push('/affixes')"
        >
          词缀工作台
        </AppButton>
        <AppButton
          :variant="route.path === '/guide' ? 'secondary' : 'ghost'"
          size="sm"
          class="hidden xl:inline-flex"
          @click="router.push('/guide')"
        >
          赛季指南
        </AppButton>

        <AppButton
          variant="secondary"
          size="sm"
          @click="toolsStore.commandPaletteOpen = true"
        >
          <Command class="h-3.5 w-3.5 text-ink-gold" />
          <span class="hidden sm:inline">命令</span>
          <kbd class="rounded-sm bg-surface-3 px-1 text-[11px] leading-[15px] text-ink-muted">Ctrl+K</kbd>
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
        <nav class="space-y-1 px-1.5">
          <template v-for="item in navItems" :key="item.id">
            <button
              v-if="item.active"
              type="button"
              :title="isCollapsed ? item.label : undefined"
              :class="[
                'flex w-full items-center gap-2.5 rounded-sm px-2.5 py-2 text-[13px] leading-[20px] font-medium transition-colors duration-120 cursor-pointer',
                isNavActive(item.to)
                  ? 'border border-edge-gold bg-brand-gold-soft text-ink-gold'
                  : 'border border-transparent text-ink-secondary hover:bg-surface-3 hover:text-ink-primary',
                isCollapsed && 'justify-center px-0',
              ]"
              @click="router.push(item.to)"
            >
              <component :is="item.icon" class="h-4 w-4 shrink-0" />
              <span v-if="!isCollapsed" class="truncate">{{ item.label }}</span>
            </button>

            <div
              v-else
              :title="isCollapsed ? `${item.label} (${item.phase})` : `${item.phase} 阶段迁移`"
              :class="[
                'flex w-full items-center justify-between gap-2 rounded-sm px-2.5 py-1.5 text-[12px] leading-[18px] text-ink-muted/75 select-none',
                isCollapsed && 'justify-center px-0',
              ]"
            >
              <div class="flex min-w-0 items-center gap-2.5">
                <component :is="item.icon" class="h-4 w-4 shrink-0 opacity-70" />
                <span v-if="!isCollapsed" class="truncate">{{ item.label }}</span>
              </div>
              <span
                v-if="!isCollapsed && item.phase"
                class="rounded-sm bg-surface-2 px-1 text-[11px] leading-[15px] tabular-nums text-ink-muted"
              >
                {{ item.phase }}
              </span>
            </div>
          </template>
        </nav>

        <div class="space-y-2 border-t border-edge-subtle px-1.5 pt-2">
          <WorldEventRailStrip :collapsed="isCollapsed" />

          <div
            v-if="!isCollapsed"
            class="rounded-sm border border-edge-subtle bg-surface-2 px-2.5 py-1.5 text-[11px] leading-[15px] text-ink-secondary tabular-nums"
          >
            <p class="font-semibold text-ink-bronze">目标参考 BD</p>
            <p class="mt-0.5 truncate text-ink-primary">
              {{ appStore.bootstrap?.activePreset || '未选择目标方案' }}
            </p>
            <p class="mt-0.5 truncate text-ink-muted">
              版本 {{ appStore.bootstrap?.appVersion ?? '—' }}
            </p>
          </div>

          <div :class="['flex', isCollapsed ? 'justify-center' : 'justify-end px-1']">
            <AppButton
              variant="icon"
              size="sm"
              :tooltip="isCollapsed ? '展开导航轨 ([)' : '折叠导航轨 ([)'"
              :disabled="isAutoCompact"
              @click="appStore.toggleNavCollapsed()"
            >
              <PanelLeftOpen v-if="isCollapsed" class="h-4 w-4" />
              <PanelLeftClose v-else class="h-4 w-4" />
            </AppButton>
          </div>
        </div>
      </aside>

      <!-- 右侧内容区 -->
      <main class="h-full min-w-0 flex-1 overflow-x-hidden overflow-y-auto bg-surface-0">
        <slot />
      </main>
    </div>

    <CommandPaletteModal />
    <ItemCompareDrawer />
    <BossPartyDrawer />
    <RuneCraftDrawer />
  </div>
</template>
