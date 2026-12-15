<script setup lang="ts">
import { computed, onMounted } from 'vue';
import { useRouter } from 'vue-router';
import {
  ArrowRight,
  CheckCircle2,
  Circle,
  Compass,
  Pin,
  RotateCcw,
  Sparkles,
  Swords,
  Users,
} from 'lucide-vue-next';
import {
  AppBadge,
  AppButton,
  AppCard,
  AppEmptyState,
  AppModal,
  AppSelect,
  AppSkeleton,
  type SelectOption,
} from '@/components/ui';
import { useToast } from '@/composables/useToast';
import { useSeasonStore, type SeasonTab } from '@/stores/season';
import { useToolsStore } from '@/stores/tools';
import { ref } from 'vue';

const router = useRouter();
const toast = useToast();
const season = useSeasonStore();
const tools = useToolsStore();

const resetConfirmOpen = ref(false);

const tabItems: { key: SeasonTab; label: string }[] = [
  { key: 'guide', label: 'ROI 下一步 & 里程碑' },
  { key: 'systems', label: 'S16 核心系统详解' },
  { key: 'classes', label: '职业雕文与附魔速查' },
  { key: 'loot', label: '本方案掉落清单' },
];

const stageOverrideOptions: SelectOption[] = [
  { value: 'auto', label: '自动推算（装备快照 + 进度）' },
  { value: 'leveling', label: '锁定：1–70 级极速开荒期' },
  { value: 'torment1', label: '锁定：折磨 I–IV 初入终局' },
  { value: 'torment2_3', label: '锁定：折磨 V–VIII 套装跃升' },
  { value: 'torment4', label: '锁定：折磨 IX–XII 冲层太古' },
];

const stageFilterButtons = [
  { key: 'all', label: '全部阶段' },
  { key: 'leveling', label: '1–70 开荒' },
  { key: 'torment1', label: '折磨 I–IV' },
  { key: 'torment2_3', label: '折磨 V–VIII' },
  { key: 'torment4', label: '折磨 IX–XII' },
];

const filteredMilestones = computed(() => {
  const list = season.overview?.milestones ?? [];
  if (season.stageFilter === 'all') return list;
  return list.filter((m) => m.stage === season.stageFilter);
});

const selectedSkillPlan = computed(() => {
  const plans = season.overview?.skillPlans ?? [];
  if (plans.length === 0) return null;
  return plans.find((p) => p.classId === season.overview?.selectedClassId) ?? plans[0];
});

onMounted(() => {
  void season.load();
});

async function handleToggleMilestone(id: string, current: boolean) {
  await season.toggleMilestone(id, !current);
  toast.success(!current ? '已打卡完成里程碑' : '已取消里程碑完成标记');
}

async function handleStageOverride(val: string) {
  await season.setStageOverride(val);
  toast.info('已更新当前赛季阶段推算策略');
}

async function handleActionTarget(target: string) {
  if (target === 'BuildsHub') await router.push('/hub');
  else if (target === 'BuildStudio') await router.push('/');
  else if (target === 'AffixWorkbench') await router.push('/affixes');
}

async function confirmResetProgress() {
  await season.resetProgress();
  resetConfirmOpen.value = false;
  toast.info('已重置全部 S16 进度打卡');
}
</script>

<template>
  <div class="flex h-full flex-col overflow-hidden lg:flex-row">
    <!-- Template B 左侧 248px 导航与总进度概览 -->
    <aside class="shrink-0 border-b border-edge-subtle bg-surface-1 p-3 lg:w-[248px] lg:border-r lg:border-b-0 lg:flex lg:flex-col lg:justify-between">
      <div class="space-y-3">
        <div>
          <h1 class="font-display text-[16px] leading-[22px] font-bold text-ink-primary">
            S16 赛季指南
          </h1>
          <p class="mt-0.5 text-[11px] leading-[15px] text-ink-muted">
            零内存读取 · 阶段自判 · 定点刷图
          </p>
        </div>

        <div
          v-if="season.overview"
          class="rounded-md border border-edge-gold bg-brand-gold-soft/20 p-2.5 space-y-2"
        >
          <div class="flex items-center justify-between text-[12px] leading-[18px]">
            <span class="font-semibold text-ink-gold">
              {{ season.overview.recommendation.detectedStageLabel }}
            </span>
            <span class="font-mono text-[12px] leading-[18px] font-bold text-ink-gold tabular-nums">
              {{ season.overview.recommendation.completionPercent }}%
            </span>
          </div>
          <div class="h-1.5 w-full overflow-hidden rounded-full bg-surface-3">
            <div
              class="h-full rounded-full bg-ink-gold transition-[width] duration-200"
              :style="{ width: `${season.overview.recommendation.completionPercent}%` }"
            />
          </div>
          <p class="text-[11px] leading-[15px] text-ink-secondary tabular-nums">
            已完成 {{ season.overview.recommendation.completedCount }} / {{ season.overview.recommendation.totalCount }} 项
          </p>
        </div>

        <nav class="flex gap-1.5 overflow-x-auto lg:flex-col lg:overflow-visible">
          <button
            v-for="tab in tabItems"
            :key="tab.key"
            type="button"
            :class="[
              'flex shrink-0 items-center justify-between rounded-md border px-2.5 py-2 text-[13px] leading-[20px] font-medium transition-colors duration-120 cursor-pointer',
              season.activeTab === tab.key
                ? 'border-edge-gold bg-brand-gold-soft text-ink-gold'
                : 'border-transparent bg-surface-2/60 text-ink-secondary hover:bg-surface-3 hover:text-ink-primary',
            ]"
            @click="season.activeTab = tab.key"
          >
            <span>{{ tab.label }}</span>
          </button>
        </nav>

        <div v-if="season.overview" class="hidden space-y-2 border-t border-edge-subtle pt-3 lg:block">
          <label class="block text-[11px] leading-[15px] font-semibold text-ink-muted">
            阶段判定方式
          </label>
          <AppSelect
            :model-value="season.overview.selectedStageOverride"
            :options="stageOverrideOptions"
            @update:model-value="handleStageOverride"
          />
        </div>
      </div>

      <div class="hidden space-y-1.5 border-t border-edge-subtle pt-3 lg:block">
        <AppButton variant="secondary" size="sm" class="w-full justify-start" @click="tools.openDrawer('bossParty')">
          <Users class="h-3.5 w-3.5 text-ink-gold" />
          打开 Boss AA 车队条
        </AppButton>
        <AppButton variant="secondary" size="sm" class="w-full justify-start" @click="tools.openDrawer('runes')">
          <Sparkles class="h-3.5 w-3.5 text-ink-gold" />
          符文 3 合 1 扫描器
        </AppButton>
        <AppButton variant="ghost" size="sm" class="w-full justify-start" @click="resetConfirmOpen = true">
          <RotateCcw class="h-3.5 w-3.5" />
          重置赛季打卡进度
        </AppButton>
      </div>
    </aside>

    <!-- 右侧内容区 -->
    <section class="min-h-0 min-w-0 flex-1 overflow-y-auto p-3 sm:p-4">
      <div v-if="season.loading && !season.overview" class="space-y-3">
        <AppSkeleton class="h-[110px]" />
        <AppSkeleton class="h-[180px]" />
      </div>

      <template v-else-if="season.overview">
        <!-- Tab 1: ROI 下一步 & 里程碑 -->
        <div v-if="season.activeTab === 'guide'" class="space-y-4">
          <div class="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 class="text-[16px] leading-[22px] font-bold text-ink-primary">
                {{ season.overview.seasonName }}
              </h2>
              <p class="mt-0.5 text-[12px] leading-[18px] text-ink-secondary">
                {{ season.overview.recommendation.detectionSourceNote }}
              </p>
            </div>
            <AppBadge tone="gold" size="md">
              当前方案：{{ season.overview.activePresetName || '未选方案' }}
            </AppBadge>
          </div>

          <!-- Top 3 ROI 下一步推荐 -->
          <div class="space-y-2">
            <h3 class="text-[13px] leading-[20px] font-semibold text-ink-bronze">
              当前最高 ROI 行动建议 (Next-Best Action Top 3)
            </h3>
            <div class="grid grid-cols-1 gap-2.5 xl:grid-cols-3">
              <AppCard
                v-for="(act, idx) in season.overview.recommendation.nextBestActions"
                :key="act.id"
                variant="elevated"
                padding="md"
                class="flex flex-col justify-between gap-2.5 border-edge-gold/55"
              >
                <div class="space-y-1.5">
                  <div class="flex items-center justify-between gap-2">
                    <AppBadge tone="gold" size="sm">
                      推荐 #{{ idx + 1 }} · ROI {{ act.priorityScore }}
                    </AppBadge>
                    <AppBadge tone="info" size="sm">
                      {{ act.dynamicReasonBadge }}
                    </AppBadge>
                  </div>
                  <h4 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
                    {{ act.title }}
                  </h4>
                  <p class="text-[12px] leading-[18px] text-ink-secondary">
                    {{ act.summary }}
                  </p>
                </div>

                <div class="flex items-center justify-between border-t border-edge-subtle pt-2">
                  <AppButton variant="primary" size="sm" @click="handleToggleMilestone(act.id, false)">
                    <CheckCircle2 class="h-3.5 w-3.5" />
                    标为已完成
                  </AppButton>
                  <AppButton
                    v-if="act.actionTarget"
                    variant="ghost"
                    size="sm"
                    @click="handleActionTarget(act.actionTarget)"
                  >
                    前往联动页
                    <ArrowRight class="h-3.5 w-3.5" />
                  </AppButton>
                </div>
              </AppCard>
            </div>
          </div>

          <!-- 全部阶段里程碑清单 -->
          <div class="space-y-2.5">
            <div class="flex flex-wrap items-center justify-between gap-2">
              <h3 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
                全链路进度清单 ({{ filteredMilestones.length }})
              </h3>
              <div class="flex flex-wrap gap-1.5">
                <button
                  v-for="btn in stageFilterButtons"
                  :key="btn.key"
                  type="button"
                  :class="[
                    'rounded-sm border px-2 py-1 text-[11px] leading-[15px] transition-colors duration-120 cursor-pointer',
                    season.stageFilter === btn.key
                      ? 'border-edge-gold bg-brand-gold-soft text-ink-gold'
                      : 'border-edge-subtle bg-surface-2 text-ink-secondary hover:text-ink-primary',
                  ]"
                  @click="season.stageFilter = btn.key"
                >
                  {{ btn.label }}
                </button>
              </div>
            </div>

            <div class="space-y-2">
              <AppCard
                v-for="ms in filteredMilestones"
                :key="ms.id"
                variant="interactive"
                padding="sm"
                :class="[
                  'flex items-start justify-between gap-3',
                  ms.completed && 'opacity-70',
                ]"
                @click="handleToggleMilestone(ms.id, ms.completed)"
              >
                <div class="flex min-w-0 items-start gap-2.5">
                  <CheckCircle2
                    v-if="ms.completed"
                    class="mt-0.5 h-4 w-4 shrink-0 text-status-success"
                  />
                  <Circle
                    v-else
                    class="mt-0.5 h-4 w-4 shrink-0 text-ink-muted"
                  />
                  <div class="min-w-0 space-y-1">
                    <div class="flex flex-wrap items-center gap-1.5">
                      <span
                        :class="[
                          'text-[13px] leading-[20px] font-semibold',
                          ms.completed ? 'line-through text-ink-muted' : 'text-ink-primary',
                        ]"
                      >
                        {{ ms.title }}
                      </span>
                      <AppBadge tone="neutral" size="sm">{{ ms.roiTag }}</AppBadge>
                      <AppBadge tone="info" size="sm">{{ ms.difficulty }}</AppBadge>
                    </div>
                    <p class="text-[12px] leading-[18px] text-ink-secondary">
                      {{ ms.summary }}
                    </p>
                  </div>
                </div>

                <AppBadge :tone="ms.completed ? 'success' : 'neutral'" size="sm" class="shrink-0">
                  {{ ms.stageLabel }}
                </AppBadge>
              </AppCard>
            </div>
          </div>
        </div>

        <!-- Tab 2: S16 核心系统详解 -->
        <div v-else-if="season.activeTab === 'systems'" class="grid grid-cols-1 gap-3 lg:grid-cols-2">
          <AppCard
            v-for="sys in season.overview.seasonSystems"
            :key="sys.id"
            variant="elevated"
            padding="md"
            class="space-y-2.5"
          >
            <div class="flex items-start justify-between gap-2 border-b border-edge-subtle pb-2">
              <h3 class="text-[15px] leading-[22px] font-bold text-ink-gold">
                {{ sys.title }}
              </h3>
              <AppBadge tone="gold" size="sm">{{ sys.tag }}</AppBadge>
            </div>
            <p class="text-[13px] leading-[20px] text-ink-secondary">
              {{ sys.summary }}
            </p>
            <ul class="space-y-1 text-[12px] leading-[18px] text-ink-primary">
              <li v-for="(step, i) in sys.steps" :key="i" class="flex items-start gap-2">
                <span class="font-mono text-ink-gold tabular-nums">{{ i + 1 }}.</span>
                <span>{{ step }}</span>
              </li>
            </ul>
            <p
              v-if="sys.avoidTip"
              class="rounded-sm border border-status-warning/40 bg-status-warning/10 px-2.5 py-1.5 text-[12px] leading-[18px] text-status-warning"
            >
              避坑提醒：{{ sys.avoidTip }}
            </p>
          </AppCard>
        </div>

        <!-- Tab 3: 职业雕文与附魔速查 -->
        <div v-else-if="season.activeTab === 'classes'" class="space-y-3">
          <div class="flex flex-wrap gap-1.5">
            <button
              v-for="plan in season.overview.skillPlans"
              :key="plan.classId"
              type="button"
              :class="[
                'rounded-sm border px-3 py-1.5 text-[12px] leading-[18px] font-medium transition-colors duration-120 cursor-pointer',
                selectedSkillPlan?.classId === plan.classId
                  ? 'border-edge-gold bg-brand-gold-soft text-ink-gold'
                  : 'border-edge-subtle bg-surface-2 text-ink-secondary hover:text-ink-primary',
              ]"
              @click="season.setSelectedClass(plan.classId)"
            >
              {{ plan.className }}
            </button>
          </div>

          <AppCard v-if="selectedSkillPlan" variant="panel" padding="md" class="space-y-3">
            <h2 class="text-[16px] leading-[22px] font-bold text-ink-gold">
              {{ selectedSkillPlan.className }} · S16 开荒/终局核心配置参考
            </h2>
            <div class="grid grid-cols-1 gap-3 md:grid-cols-2">
              <div class="rounded-sm border border-edge-subtle bg-surface-2 p-2.5">
                <p class="text-[11px] leading-[15px] font-semibold text-ink-muted">主力主动技能组</p>
                <p class="mt-1 text-[13px] leading-[20px] text-ink-primary">{{ selectedSkillPlan.activeSkills }}</p>
              </div>
              <div class="rounded-sm border border-edge-subtle bg-surface-2 p-2.5">
                <p class="text-[11px] leading-[15px] font-semibold text-ink-muted">关键被动与机制核心</p>
                <p class="mt-1 text-[13px] leading-[20px] text-ink-primary">{{ selectedSkillPlan.keyPassive }}</p>
              </div>
              <div class="rounded-sm border border-edge-subtle bg-surface-2 p-2.5">
                <p class="text-[11px] leading-[15px] font-semibold text-ink-muted">巅峰雕文升级顺位</p>
                <p class="mt-1 text-[13px] leading-[20px] text-ink-gold">{{ selectedSkillPlan.glyphOrder }}</p>
              </div>
              <div class="rounded-sm border border-edge-subtle bg-surface-2 p-2.5">
                <p class="text-[11px] leading-[15px] font-semibold text-ink-muted">秘术师附魔 / 回火优先级</p>
                <p class="mt-1 text-[13px] leading-[20px] text-ink-primary">{{ selectedSkillPlan.enchantPriority }}</p>
              </div>
            </div>
            <div class="rounded-sm border border-edge-gold/40 bg-brand-gold-soft/15 px-3 py-2 text-[12px] leading-[18px] text-ink-secondary">
              战争计划建议：{{ selectedSkillPlan.warPlanTips }}
            </div>
          </AppCard>
        </div>

        <!-- Tab 4: 本方案掉落清单 -->
        <div v-else class="space-y-3">
          <div class="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 class="text-[14px] leading-[20px] font-semibold text-ink-primary">
                当前方案核心暗金 &amp; 威能定点刷取清单
              </h2>
              <p class="text-[12px] leading-[18px] text-ink-muted">
                与顶部方案及《LootChecklistProgress.json》实时联动，已刷到可一键打卡，或置顶重点刷取目标。
              </p>
            </div>
            <AppButton variant="secondary" size="sm" @click="router.push('/hub')">
              <Compass class="h-3.5 w-3.5" />
              切换方案
            </AppButton>
          </div>

          <AppEmptyState
            v-if="season.overview.lootChecklist.length === 0"
            title="当前方案暂无预设暗金或威能"
            description="前往 BD 大厅导入一套精选或暗黑核 BD，这里会自动整理对应的 Boss 刷取地点与门票要求。"
            action-label="打开 BD 大厅"
            @action="router.push('/hub')"
          />

          <div v-else class="space-y-2">
            <AppCard
              v-for="item in season.overview.lootChecklist"
              :key="item.key"
              variant="elevated"
              padding="sm"
              class="flex flex-wrap items-center justify-between gap-2"
            >
              <div class="min-w-0 flex-1 space-y-1">
                <div class="flex flex-wrap items-center gap-1.5">
                  <AppBadge :tone="item.isMythic ? 'warning' : item.kind === 'unique' ? 'gold' : 'info'" size="sm">
                    {{ item.kindLabel }}
                  </AppBadge>
                  <span
                    :class="[
                      'text-[14px] leading-[20px] font-semibold',
                      item.isMythic ? 'text-rarity-mythic' : item.kind === 'unique' ? 'text-rarity-unique' : 'text-rarity-legendary',
                      item.acquired && 'line-through opacity-75',
                    ]"
                  >
                    {{ item.name }}
                  </span>
                </div>
                <p class="text-[12px] leading-[18px] text-ink-secondary">
                  出处：{{ item.bossName }}
                  <span v-if="item.bossLocation"> · {{ item.bossLocation }}</span>
                  <span v-if="item.bossMaterials" class="text-ink-gold"> · 门票 {{ item.bossMaterials }}</span>
                </p>
              </div>

              <div class="flex shrink-0 items-center gap-1.5">
                <AppButton
                  variant="icon"
                  size="sm"
                  tooltip="置顶为重点刷取目标"
                  @click="season.toggleLootTarget(item.key, 'pinned', !item.pinned)"
                >
                  <Pin :class="['h-3.5 w-3.5', item.pinned ? 'text-ink-gold' : 'text-ink-muted']" />
                </AppButton>
                <AppButton
                  :variant="item.acquired ? 'secondary' : 'primary'"
                  size="sm"
                  @click="season.toggleLootTarget(item.key, 'acquired', !item.acquired)"
                >
                  <Swords v-if="!item.acquired" class="h-3.5 w-3.5" />
                  <CheckCircle2 v-else class="h-3.5 w-3.5 text-status-success" />
                  {{ item.acquired ? '已刷到' : '标记已刷到' }}
                </AppButton>
              </div>
            </AppCard>
          </div>
        </div>
      </template>
    </section>

    <AppModal
      v-model:open="resetConfirmOpen"
      size="sm"
      danger
      title="重置 S16 赛季进度"
      description="确认清空所有已打卡的赛季里程碑并恢复为自动阶段推算吗？"
      confirm-label="确认重置"
      @confirm="confirmResetProgress"
    />
  </div>
</template>
