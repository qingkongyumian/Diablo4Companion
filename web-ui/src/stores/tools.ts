import { defineStore } from 'pinia';
import { ref } from 'vue';
import { eventsApi, toolsApi } from '@/api/endpoints';
import type {
  BossPartyStatePayload,
  CompareStatePayload,
  RunewordCraftReportDto,
  WorldEventsPayloadDto,
} from '@/api/types';

export type ActiveToolDrawer = 'compare' | 'bossParty' | 'runes' | null;

function formatSeconds(sec: number): string {
  const clamped = Math.max(0, sec);
  const h = Math.floor(clamped / 3600);
  const m = Math.floor((clamped % 3600) / 60);
  const s = clamped % 60;
  const pad = (n: number) => String(n).padStart(2, '0');
  return h > 0 ? `${h}:${pad(m)}:${pad(s)}` : `${pad(m)}:${pad(s)}`;
}

export const useToolsStore = defineStore('tools', () => {
  const worldEvents = ref<WorldEventsPayloadDto | null>(null);
  const commandPaletteOpen = ref(false);
  const activeDrawer = ref<ActiveToolDrawer>(null);

  const compareState = ref<CompareStatePayload | null>(null);
  const bossPartyState = ref<BossPartyStatePayload | null>(null);
  const runesReport = ref<RunewordCraftReportDto | null>(null);

  let tickTimer: ReturnType<typeof setInterval> | null = null;
  let syncCounter = 0;
  let unsubCompare: (() => void) | null = null;
  let unsubBoss: (() => void) | null = null;

  async function fetchWorldEvents(): Promise<void> {
    try {
      worldEvents.value = await eventsApi.getWorldEvents();
    } catch {
      // Resilient in headless/mock environments
    }
  }

  function startWorldEventClock(): void {
    void fetchWorldEvents();
    if (!tickTimer) {
      tickTimer = setInterval(() => {
        syncCounter++;
        if (syncCounter % 60 === 0) {
          void fetchWorldEvents();
          return;
        }
        const ev = worldEvents.value;
        if (!ev) return;
        for (const item of [ev.helltide, ev.worldBoss, ev.legion]) {
          if (item.remainingSeconds > 0) {
            item.remainingSeconds -= 1;
            item.countdownText = formatSeconds(item.remainingSeconds);
          } else {
            void fetchWorldEvents();
            break;
          }
        }
      }, 1000);
    }

    if (!unsubCompare) {
      unsubCompare = toolsApi.onCompareUpdated((payload) => {
        compareState.value = payload;
      });
    }
    if (!unsubBoss) {
      unsubBoss = toolsApi.onBossPartyUpdated((payload) => {
        bossPartyState.value = payload;
      });
    }
  }

  function stopWorldEventClock(): void {
    if (tickTimer) {
      clearInterval(tickTimer);
      tickTimer = null;
    }
    unsubCompare?.();
    unsubBoss?.();
    unsubCompare = null;
    unsubBoss = null;
  }

  async function openDrawer(drawer: Exclude<ActiveToolDrawer, null>): Promise<void> {
    activeDrawer.value = drawer;
    if (drawer === 'compare') {
      compareState.value = await toolsApi.getCompareState();
    } else if (drawer === 'bossParty') {
      bossPartyState.value = await toolsApi.getBossPartyState();
    } else if (drawer === 'runes') {
      runesReport.value = await toolsApi.getRunesReport();
    }
  }

  function closeDrawer(): void {
    activeDrawer.value = null;
  }

  async function controlCompare(action: 'idle' | 'captureA' | 'captureB' | 'auto' | 'swap' | 'clear'): Promise<void> {
    compareState.value = await toolsApi.controlCompare(action);
  }

  async function bossPartyAction(params: {
    action: 'setBoss' | 'updateMember' | 'recordTurn' | 'recordMember' | 'undo' | 'mythic' | 'reset';
    bossName?: string;
    index?: number;
    name?: string;
    remainingSets?: number;
    delta?: number;
  }): Promise<void> {
    bossPartyState.value = await toolsApi.bossPartyAction(params);
  }

  async function setRuneOwnedCount(runeId: string, count: number): Promise<void> {
    runesReport.value = await toolsApi.setRuneOwnedCount(runeId, count);
  }

  return {
    worldEvents,
    commandPaletteOpen,
    activeDrawer,
    compareState,
    bossPartyState,
    runesReport,
    fetchWorldEvents,
    startWorldEventClock,
    stopWorldEventClock,
    openDrawer,
    closeDrawer,
    controlCompare,
    bossPartyAction,
    setRuneOwnedCount,
  };
});
