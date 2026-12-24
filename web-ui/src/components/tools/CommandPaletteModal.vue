<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import {
  Activity,
  BookOpen,
  Camera,
  Coins,
  Compass,
  Eye,
  Filter,
  GitCompare,
  Layers,
  Palette,
  Settings,
  SlidersHorizontal,
  Sparkles,
  Swords,
  Users,
  Wand2,
} from 'lucide-vue-next';
import {
  DialogContent,
  DialogOverlay,
  DialogPortal,
  DialogRoot,
  DialogTitle,
} from 'reka-ui';
import { AppBadge, AppSearchInput } from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { useAffixesStore } from '@/stores/affixes';
import { useAppStore } from '@/stores/app';
import { useStudioStore } from '@/stores/studio';
import { useToolsStore } from '@/stores/tools';

const router = useRouter();
const toast = useToast();
const appStore = useAppStore();
const tools = useToolsStore();
const studio = useStudioStore();
const affixes = useAffixesStore();

const query = ref('');
const searchRef = ref<InstanceType<typeof AppSearchInput> | null>(null);

interface CommandEntry {
  id: string;
  group: string;
  label: string;
  hint: string;
  icon: unknown;
  run: () => void | Promise<void>;
}

const staticCommands: CommandEntry[] = [
  { id: 'nav-studio', group: '工作区跳转', label: '打开「我的构筑」(Build Studio)', hint: '装备 / 技能 / 巅峰 / 战争计划', icon: Swords, run: () => void router.push('/') },
  { id: 'nav-hub', group: '工作区跳转', label: '打开「BD 大厅」', hint: '社区网站 / 方案库 / 分享码', icon: Compass, run: () => void router.push('/hub') },
  { id: 'nav-affixes', group: '工作区跳转', label: '打开「词缀工作台」', hint: '千条词缀检索 / 部位矩阵', icon: Filter, run: () => void router.push('/affixes') },
  { id: 'nav-guide', group: '工作区跳转', label: '打开「S16 赛季指南」', hint: 'ROI 下一步 / 掉落清单', icon: BookOpen, run: () => void router.push('/guide') },
  { id: 'nav-telemetry', group: '工作区跳转', label: '打开「刷图监控」', hint: 'OCR 耗时折线 / 刷图秒表', icon: Activity, run: () => void router.push('/telemetry') },
  { id: 'nav-trade', group: '工作区跳转', label: '打开「交易监控」', hint: '高价值交易规则列表', icon: Coins, run: () => void router.push('/trade') },
  { id: 'nav-settings', group: '工作区跳转', label: '打开「系统设置」', hint: '语言 / 引擎 / 快捷键录制', icon: Settings, run: () => void router.push('/settings') },
  { id: 'nav-gallery', group: '工作区跳转', label: '打开「组件画廊」', hint: 'UI 设计系统规范验证', icon: Palette, run: () => void router.push('/__gallery') },
  { id: 'tool-compare', group: '伴侣抽屉工具', label: '装备 A vs B 智能对比', hint: '悬停双对比 + 洗词缀建议', icon: GitCompare, run: () => tools.openDrawer('compare') },
  { id: 'tool-boss', group: '伴侣抽屉工具', label: '4 人 Boss AA 车队条', hint: '门票轮次 / 神话掉落 / 战报', icon: Users, run: () => tools.openDrawer('bossParty') },
  { id: 'tool-runes', group: '伴侣抽屉工具', label: '符文之语 3 合 1 扫描器', hint: '缺口检查 / 安全合橙分析', icon: Sparkles, run: () => tools.openDrawer('runes') },
  {
    id: 'tool-enchant',
    group: '伴侣抽屉工具',
    label: '秘术师附魔 / 回火词缀池',
    hint: '部位互斥组 + 洗出概率估算',
    icon: Wand2,
    run: async () => {
      await router.push('/affixes');
      await affixes.openEnchantPool();
    },
  },
  {
    id: 'overlay-toggle',
    group: '游戏内原生浮层',
    label: '开启 / 暂停游戏内识别浮层',
    hint: '对应全局热键 Ctrl+F12',
    icon: Eye,
    run: async () => {
      const state = await appStore.toggleOverlay();
      if (state) toast.success(state.isEnabled ? '游戏内识别浮层已开启' : '游戏内识别浮层已暂停');
    },
  },
  {
    id: 'overlay-quickhud',
    group: '游戏内原生浮层',
    label: '呼出游戏内快捷控制条 (Quick HUD)',
    hint: '对应全局热键 Ctrl+Shift+F9',
    icon: SlidersHorizontal,
    run: async () => {
      await appStore.openOverlayToolWindow('quickHud');
    },
  },
  {
    id: 'overlay-paragon',
    group: '游戏内原生浮层',
    label: '打开巅峰盘置顶半透明跟点窗',
    hint: '原生穿透浮层，游戏内直接跟点',
    icon: Layers,
    run: async () => {
      await appStore.openOverlayToolWindow('paragonOverlay');
    },
  },
  {
    id: 'overlay-lootguide',
    group: '游戏内原生浮层',
    label: '打开游戏内掉落攻略浮窗',
    hint: '对应全局热键 Ctrl+Shift+L',
    icon: BookOpen,
    run: async () => {
      await appStore.openOverlayToolWindow('lootGuide');
    },
  },
  {
    id: 'overlay-feedback',
    group: '游戏内原生浮层',
    label: '一键采集 OCR 误识反馈样本',
    hint: '对应全局热键 Ctrl+Shift+F8',
    icon: Camera,
    run: async () => {
      const res = await appStore.recordOverlayFeedback('CommandPalette');
      if (res.success) toast.success(res.summary);
      else toast.warning(res.summary || '当前无可用游戏截屏样本');
    },
  },
];

const filteredCommands = computed(() => {
  const presetEntries: CommandEntry[] = studio.presets.map((p) => ({
    id: `preset-${p.name}`,
    group: '快速切换构筑方案',
    label: p.name,
    hint: `${p.className} · ${p.affixCount} 词缀`,
    icon: Swords,
    run: async () => {
      await studio.activatePreset(p.name);
      if (router.currentRoute.value.path === '/hub') await router.push('/');
      toast.success(`已切换构筑方案「${p.name}」`);
    },
  }));

  const downloads: CommandEntry[] = studio.library.filter(group => !group.rows.some(row => row.preset)).map(group => ({
    id: group.key,
    group: '快速切换构筑方案',
    label: group.name,
    hint: `${group.source} · ${group.rows.length} 个阶段`,
    icon: Swords,
    run: async () => {
      await studio.activatePreset(group);
      if (router.currentRoute.value.path === '/hub') await router.push('/');
      toast.success(`已启动「${group.name}」`);
    },
  }));
  const all = [...staticCommands, ...downloads, ...presetEntries];
  const q = query.value.trim().toLowerCase();
  if (!q) return all.slice(0, 16);
  return all.filter(
    (c) =>
      c.label.toLowerCase().includes(q) ||
      c.hint.toLowerCase().includes(q) ||
      c.group.toLowerCase().includes(q),
  );
});

watch(
  () => tools.commandPaletteOpen,
  (isOpen) => {
    if (isOpen) {
      query.value = '';
      void studio.refreshPresets();
      setTimeout(() => {
        searchRef.value?.focus();
      }, 30);
    }
  },
);

async function executeCommand(item: CommandEntry) {
  tools.commandPaletteOpen = false;
  await item.run();
}
</script>

<template>
  <DialogRoot v-model:open="tools.commandPaletteOpen">
    <DialogPortal>
      <DialogOverlay class="fixed inset-0 z-50 bg-surface-0/75" />
      <DialogContent
        class="fixed top-[14%] left-1/2 z-50 w-[580px] max-w-[calc(100vw-24px)] -translate-x-1/2 rounded-lg border border-edge-gold bg-surface-4 p-3 text-ink-primary focus:outline-none"
      >
        <DialogTitle class="sr-only">全局命令面板</DialogTitle>

        <div class="mb-2.5 flex items-center justify-between gap-2">
          <AppSearchInput
            ref="searchRef"
            v-model="query"
            placeholder="输入页面名、工具抽屉或构筑方案名称..."
            shortcut-hint="Esc"
            class="flex-1"
            @keydown.enter.prevent="filteredCommands[0] && executeCommand(filteredCommands[0])"
          />
        </div>

        <div class="max-h-[380px] space-y-1 overflow-y-auto pr-1">
          <p
            v-if="filteredCommands.length === 0"
            class="py-8 text-center text-[13px] leading-[20px] text-ink-muted"
          >
            没有匹配的命令或方案
          </p>

          <button
            v-for="item in filteredCommands"
            :key="item.id"
            type="button"
            class="flex w-full items-center justify-between gap-3 rounded-sm border border-transparent px-2.5 py-2 text-left transition-colors duration-120 hover:border-edge-subtle hover:bg-surface-3 cursor-pointer"
            @click="executeCommand(item)"
          >
            <div class="flex min-w-0 items-center gap-2.5">
              <component :is="item.icon" class="h-4 w-4 shrink-0 text-ink-gold" />
              <div class="min-w-0">
                <p class="truncate text-[13px] leading-[20px] font-medium text-ink-primary">
                  {{ item.label }}
                </p>
                <p class="truncate text-[11px] leading-[15px] text-ink-muted">
                  {{ item.hint }}
                </p>
              </div>
            </div>
            <AppBadge tone="neutral" size="sm" class="shrink-0">
              {{ item.group }}
            </AppBadge>
          </button>
        </div>
      </DialogContent>
    </DialogPortal>
  </DialogRoot>
</template>
