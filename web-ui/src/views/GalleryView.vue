<script setup lang="ts">
import { computed, ref } from 'vue';
import {
  Bell,
  Copy,
  Download,
  Filter,
  Flame,
  RefreshCw,
  ShieldAlert,
  Sparkles,
  Trash2,
} from 'lucide-vue-next';
import {
  D4AffixRow,
  D4ItemFrame,
  D4ItemTooltip,
  D4RunePair,
} from '@/components/d4';
import {
  AppBadge,
  AppButton,
  AppCard,
  AppDrawer,
  AppEmptyState,
  AppInput,
  AppModal,
  AppSearchInput,
  AppSelect,
  AppSkeleton,
  AppTabs,
} from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { useAppStore } from '@/stores/app';

const appStore = useAppStore();
const toast = useToast();

const searchText = ref('');
const inputVal = ref('太古暴击几率');
const selectedBuild = ref('spiritborn-quill');
const activeUnderlineTab = ref('overview');
const activeSegmentedTab = ref('all');
const drawerOpen = ref(false);
const modalOpen = ref(false);
const dangerModalOpen = ref(false);
const loadingDemo = ref(false);

const selectOptions = [
  { value: 'spiritborn-quill', label: 'S16 灵巫 · 飞羽齐射冲层（150层）' },
  { value: 'sorcerer-hydra', label: 'S16 法师 · 多头蛇火焰爆发' },
  { value: 'paladin-zeal', label: 'S16 圣骑士 · 狂热光环速刷' },
  { value: 'warlock-void', label: 'S16 术士 · 虚空献祭（暂未解锁）', disabled: true },
];

const underlineTabs = [
  { value: 'overview', label: '总览' },
  { value: 'skills', label: '技能', badge: 6 },
  { value: 'paragon', label: '巅峰', badge: 5 },
  { value: 'warplan', label: '战争计划', badge: 9 },
];

const segmentedTabs = [
  { value: 'all', label: '全部词缀' },
  { value: 'greater', label: '太古' },
  { value: 'tempered', label: '回火' },
];

const tokenGroups = [
  {
    title: '表面海拔 L0 ~ L4',
    items: [
      { label: 'surface-0', swatch: 'bg-surface-0' },
      { label: 'surface-1', swatch: 'bg-surface-1' },
      { label: 'surface-2', swatch: 'bg-surface-2' },
      { label: 'surface-3', swatch: 'bg-surface-3' },
      { label: 'surface-4', swatch: 'bg-surface-4' },
    ],
  },
  {
    title: '品质色 Rarity',
    items: [
      { label: 'common', swatch: 'bg-rarity-common' },
      { label: 'magic', swatch: 'bg-rarity-magic' },
      { label: 'rare', swatch: 'bg-rarity-rare' },
      { label: 'legendary', swatch: 'bg-rarity-legendary' },
      { label: 'unique', swatch: 'bg-rarity-unique' },
      { label: 'mythic', swatch: 'bg-rarity-mythic' },
    ],
  },
  {
    title: '8 大职业色',
    items: [
      { label: 'sorcerer', swatch: 'bg-class-sorcerer' },
      { label: 'druid', swatch: 'bg-class-druid' },
      { label: 'barbarian', swatch: 'bg-class-barbarian' },
      { label: 'rogue', swatch: 'bg-class-rogue' },
      { label: 'necromancer', swatch: 'bg-class-necromancer' },
      { label: 'spiritborn', swatch: 'bg-class-spiritborn' },
      { label: 'paladin', swatch: 'bg-class-paladin' },
      { label: 'warlock', swatch: 'bg-class-warlock' },
    ],
  },
];

const sampleAffixes = [
  { label: '敏捷', value: '+148', greater: true, masterworkTier: 3 as const, matched: true },
  { label: '攻击速度', value: '+13.5%', masterworkTier: 2 as const, matched: true },
  { label: '暴击伤害', value: '+112%', tempered: true, masterworkTier: 1 as const, matched: true },
  { label: '飞羽齐射重放几率', value: '+34%', tempered: true, greater: true, missing: true },
];

const filteredPreview = computed(() => {
  const q = searchText.value.trim();
  if (!q) return '未筛选（显示全部 4 条示例词缀）';
  return `关键字 "${q}" 已匹配`;
});

async function refreshRpc() {
  loadingDemo.value = true;
  const res = await appStore.loadBootstrap();
  loadingDemo.value = false;
  if (res) {
    toast.success(`app.getBootstrap 响应：v${res.appVersion} (${appStore.lastLatencyMs}ms)`);
  }
}
</script>

<template>
  <div class="mx-auto max-w-[1360px] space-y-4 p-4">
    <!-- 1. 画廊头与实时 Bootstrap 探针 -->
    <AppCard variant="panel" class="flex flex-wrap items-center justify-between gap-3">
      <div>
        <div class="flex items-center gap-2">
          <h1 class="text-[16px] leading-[22px] font-bold text-ink-gold">
            /__gallery · Diablo IV Companion 活体组件画廊
          </h1>
          <AppBadge :tone="appStore.bootstrap?.isWebViewHost ? 'success' : 'info'">
            {{ appStore.bootstrap?.isWebViewHost ? 'WebView2 实机宿主' : 'Browser Mock' }}
          </AppBadge>
        </div>
        <p class="mt-0.5 text-[12px] leading-[18px] text-ink-secondary tabular-nums">
          语言 {{ appStore.bootstrap?.appLanguage ?? '—' }} ·
          版本 {{ appStore.bootstrap?.appVersion ?? '—' }} ·
          虚拟域 {{ appStore.bootstrap?.virtualHosts.app ?? 'https://app.d4c.local' }} ·
          耗时 {{ appStore.lastLatencyMs ?? '—' }}ms
        </p>
      </div>

      <div class="flex flex-wrap items-center gap-2">
        <AppButton variant="secondary" size="sm" :loading="loadingDemo" @click="refreshRpc">
          <RefreshCw class="h-3.5 w-3.5" />
          <span>Ping app.getBootstrap</span>
        </AppButton>
        <AppButton variant="secondary" size="sm" @click="drawerOpen = true">
          打开右侧抽屉
        </AppButton>
        <AppButton variant="primary" size="sm" @click="toast.success('设计系统 Toast 通知正常')">
          <Bell class="h-3.5 w-3.5" />
          <span>触发 Toast</span>
        </AppButton>
      </div>
    </AppCard>

    <!-- 2. Design Tokens 色板矩阵 -->
    <AppCard variant="panel" class="space-y-3">
      <div class="flex items-center justify-between">
        <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
          Design Tokens 色板锁死校验（tokens.css）
        </h2>
        <AppBadge tone="gold">--color-*: initial</AppBadge>
      </div>

      <div class="grid grid-cols-1 gap-3 md:grid-cols-3">
        <div
          v-for="group in tokenGroups"
          :key="group.title"
          class="rounded-md border border-edge-subtle bg-surface-2 p-3"
        >
          <p class="mb-2 text-[12px] leading-[18px] font-semibold text-ink-bronze">
            {{ group.title }}
          </p>
          <div class="grid grid-cols-2 gap-1.5">
            <div
              v-for="tok in group.items"
              :key="tok.label"
              class="flex items-center gap-2 rounded-sm border border-edge-subtle bg-surface-1 px-2 py-1"
            >
              <span :class="['h-3.5 w-3.5 shrink-0 rounded-sm border border-edge-strong', tok.swatch]" />
              <span class="truncate font-mono text-[11px] leading-[15px] text-ink-secondary">
                {{ tok.label }}
              </span>
            </div>
          </div>
        </div>
      </div>
    </AppCard>

    <!-- 3. 基础 UI 原语（11 个核心控件） -->
    <div class="grid grid-cols-1 gap-4 lg:grid-cols-2">
      <AppCard variant="panel" class="space-y-3">
        <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
          UI 原语 · 按钮 / 徽章 / 卡片 / 输入与选择
        </h2>

        <div class="flex flex-wrap items-center gap-2">
          <AppButton variant="primary">主操作 Primary</AppButton>
          <AppButton variant="secondary">次操作 Secondary</AppButton>
          <AppButton variant="ghost">幽灵 Ghost</AppButton>
          <AppButton variant="danger" @click="dangerModalOpen = true">高危弹窗</AppButton>
          <AppButton variant="secondary" disabled>禁用</AppButton>
          <AppButton variant="primary" loading>加载中</AppButton>
          <AppButton variant="icon" tooltip="复制分享码" @click="toast.info('已复制示例分享码')">
            <Copy class="h-4 w-4" />
          </AppButton>
          <AppButton variant="icon" tooltip="导出构筑" @click="modalOpen = true">
            <Download class="h-4 w-4" />
          </AppButton>
        </div>

        <div class="flex flex-wrap items-center gap-1.5">
          <AppBadge tone="neutral">默认 Neutral</AppBadge>
          <AppBadge tone="gold">暗金 Gold</AppBadge>
          <AppBadge tone="success">已同步 11/11</AppBadge>
          <AppBadge tone="info">回火建议</AppBadge>
          <AppBadge tone="warning">缺失 2 件</AppBadge>
          <AppBadge tone="danger">短板词缀</AppBadge>
        </div>

        <div class="grid grid-cols-1 gap-2 sm:grid-cols-2">
          <AppSearchInput v-model="searchText" />
          <AppSelect v-model="selectedBuild" :options="selectOptions" />
        </div>
        <div class="grid grid-cols-1 gap-2 sm:grid-cols-2">
          <AppInput v-model="inputVal" placeholder="标准输入框" />
          <div class="flex items-center rounded-md border border-edge-subtle bg-surface-2 px-3 text-[12px] leading-[18px] text-ink-muted">
            {{ filteredPreview }}
          </div>
        </div>
      </AppCard>

      <AppCard variant="panel" class="space-y-3">
        <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
          UI 原语 · 页签 / 骨架屏 / 空状态 / 交互卡片
        </h2>

        <AppTabs v-model="activeUnderlineTab" :items="underlineTabs" variant="underline">
          <template #overview>
            <AppTabs v-model="activeSegmentedTab" :items="segmentedTabs" variant="segmented">
              <template #all>
                <div class="grid grid-cols-2 gap-2">
                  <AppCard variant="elevated" padding="sm">
                    <p class="text-[12px] leading-[18px] font-semibold text-ink-gold">L2 抬升卡片</p>
                    <p class="text-[12px] leading-[18px] text-ink-secondary">用于构筑变体与详情区块</p>
                  </AppCard>
                  <AppCard variant="interactive" padding="sm" @click="toast.info('交互卡片点击')">
                    <p class="text-[12px] leading-[18px] font-semibold text-ink-primary">可交互卡片</p>
                    <p class="text-[12px] leading-[18px] text-ink-muted">悬停高亮暗金边框</p>
                  </AppCard>
                </div>
              </template>
              <template #greater>
                <AppSkeleton variant="card" />
              </template>
              <template #tempered>
                <AppEmptyState
                  title="暂未匹配回火条目"
                  description="示例空状态组件：仅提供 1 句清晰引导与 1 个操作按钮。"
                  action-label="重置筛选"
                  :icon="Filter"
                  @action="activeSegmentedTab = 'all'"
                />
              </template>
            </AppTabs>
          </template>
          <template #skills>
            <div class="space-y-2">
              <AppSkeleton variant="row" />
              <AppSkeleton variant="row" />
            </div>
          </template>
          <template #paragon>
            <div class="flex items-center gap-2">
              <AppSkeleton variant="itemFrame" />
              <AppSkeleton variant="itemFrame" />
              <AppSkeleton variant="itemFrame" />
            </div>
          </template>
          <template #warplan>
            <p class="text-[12px] leading-[18px] text-ink-secondary">
              9 树战争计划将在 Phase 1 接入交互 SVG 拓扑画布。
            </p>
          </template>
        </AppTabs>
      </AppCard>
    </div>

    <!-- 4. D4 领域组件（装备帧 / 太古回火精造词缀行 / 暗黑4原版浮卡 / 符文联结） -->
    <AppCard variant="panel" class="space-y-3">
      <div class="flex items-center justify-between">
        <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
          D4 领域组件 · 6 大品质装备帧 / 词缀语义 / 原版浮卡 / 符文对
        </h2>
        <AppBadge tone="info">破图自动回退 SVG 剪影</AppBadge>
      </div>

      <div class="grid grid-cols-1 gap-4 lg:grid-cols-12">
        <div class="space-y-3 lg:col-span-7">
          <div class="flex flex-wrap items-center gap-2.5 rounded-md border border-edge-subtle bg-surface-2 p-3">
            <D4ItemFrame rarity="common" slot-label="普通" />
            <D4ItemFrame rarity="magic" slot-label="魔法" />
            <D4ItemFrame rarity="rare" slot-label="稀有" />
            <D4ItemFrame
              rarity="legendary"
              slot-label="手套"
              :sockets="2"
              :filled-sockets="2"
              live-state="matched"
            />
            <D4ItemFrame
              rarity="unique"
              slot-label="护符"
              :sockets="1"
              :filled-sockets="1"
              live-state="partial"
              selected
            />
            <D4ItemFrame
              rarity="mythic"
              slot-label="头盔"
              image-src="https://assets.d4c.local/__nonexistent_demo__.png"
              :sockets="2"
              :filled-sockets="1"
              live-state="missing"
            />
          </div>

          <div class="rounded-md border border-edge-subtle bg-surface-2 p-3 space-y-1">
            <D4AffixRow
              v-for="(item, idx) in sampleAffixes"
              :key="idx"
              v-bind="item"
            />
          </div>

          <D4RunePair
            ritual-name="扎克 (Xol)"
            ritual-trigger="施放其他职业技能后"
            invocation-name="克雷 (Kry)"
            invocation-effect="触发旋风拉怪汇聚周边敌人"
          />
        </div>

        <div class="flex justify-center lg:col-span-5">
          <D4ItemTooltip
            name="路西昂之冠"
            slot-name="头盔 · Helm"
            rarity="mythic"
            :item-power="900"
            :quality="25"
            base-stat-text="1,200 护甲"
            drop-source="格里戈利 · 干燥平原 · 忏悔大厅"
            :greater-count="2"
            :sockets="[{ type: 'gem', name: '无瑕的赫拉迪姆黄宝石', iconUrl: '', effect: '+150 点智力' }]"
            :affixes="sampleAffixes"
            aspect-description="每当你使用会消耗主要资源的技能时，获得 9.8%[x] 增伤，并且资源消耗增加 30%，持续 6 秒，最多叠加 6 次。"
            transfigured-text="赫拉迪姆变体：触发闪电充能时额外缩短 1.2 秒冷却。"
            live-gap-text="命中 3/4 · 缺少回火重放几率"
          />
        </div>
      </div>
    </AppCard>

    <!-- 交互抽屉与模态框验证 -->
    <AppDrawer
      v-model:open="drawerOpen"
      title="实机对比抽屉（预览）"
      subtitle="ESC 关闭 · 无 Airspace 遮挡"
      width="380"
    >
      <div class="space-y-3 text-[13px] leading-[20px] text-ink-secondary">
        <p>右侧抽屉在 WebView2 内以纯 CSS/DOM 渲染，支持平滑滑出与 ESC 逐层关闭。</p>
        <div class="flex items-center gap-2 rounded-md border border-edge-subtle bg-surface-2 p-3">
          <Flame class="h-4 w-4 text-rarity-legendary shrink-0" />
          <span>成型度 84% · 优先补齐手套回火词缀</span>
        </div>
      </div>
      <template #footer>
        <div class="flex justify-end">
          <AppButton variant="primary" size="sm" @click="drawerOpen = false">完成</AppButton>
        </div>
      </template>
    </AppDrawer>

    <AppModal
      v-model:open="modalOpen"
      title="导出构筑预设"
      description="标准确认对话框示例：左取消，右主确认。"
      size="sm"
      confirm-label="立即导出"
      @confirm="modalOpen = false; toast.success('导出示例完成')"
    >
      <div class="flex items-center gap-2 rounded-md border border-edge-subtle bg-surface-2 p-3 text-[12px] leading-[18px] text-ink-secondary">
        <Sparkles class="h-4 w-4 text-ink-gold shrink-0" />
        <span>将导出当前预设及词缀过滤规则。</span>
      </div>
    </AppModal>

    <AppModal
      v-model:open="dangerModalOpen"
      title="删除构筑方案"
      description="高危操作默认焦点锁定在「取消」，防止误按 Enter 删除。"
      size="sm"
      confirm-label="确认删除"
      danger
      @confirm="dangerModalOpen = false; toast.warning('已取消演示删除')"
    >
      <div class="flex items-center gap-2 rounded-md border border-status-danger/40 bg-status-danger/10 p-3 text-[12px] leading-[18px] text-status-danger">
        <ShieldAlert class="h-4 w-4 shrink-0" />
        <Trash2 class="h-4 w-4 shrink-0" />
        <span>删除后无法恢复（画廊安全演示模式）。</span>
      </div>
    </AppModal>
  </div>
</template>
