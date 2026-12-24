export interface RpcRequest {
  id: number;
  method: string;
  params?: Record<string, unknown>;
}

export interface RpcErrorPayload {
  code: string;
  message: string;
  data?: unknown;
}

export interface RpcResponse<T = unknown> {
  id?: number;
  result?: T;
  error?: RpcErrorPayload;
}

export interface RpcEventMessage<T = unknown> {
  event: string;
  data?: T;
}

export interface VirtualHostsInfo {
  app: string;
  assets: string;
  static: string;
}

export interface UpdateInfoDto {
  available: boolean;
  latestTag: string;
  releaseUrl: string;
}

export interface BootstrapPayload {
  appVersion: string;
  appLanguage: string;
  affixLanguage: string;
  theme: string;
  activePreset: string;
  presetCount: number;
  isDebugMode: boolean;
  isWebViewHost: boolean;
  isMaximized: boolean;
  webViewVersion: string;
  virtualHosts: VirtualHostsInfo;
  startRoute: string;
  timestampUtc: string;
  updateInfo?: UpdateInfoDto | null;
}

export type WindowControlAction =
  | 'minimize'
  | 'toggleMaximize'
  | 'close'
  | 'startDrag'
  | 'getState';

export interface WindowStatePayload {
  isMaximized: boolean;
  isTopMost: boolean;
  width: number;
  height: number;
}

export interface OpenPathResult {
  opened: string;
}

export interface PresetSummary {
  sourceAuthor?: string | null;
  sourceStageId?: string | null;
  isLastUsedStage?: boolean;
  name: string;
  classKey: string;
  classShortCode: string;
  className: string;
  linkedBuildId?: string;
  sourceSite: string;
  sourceBuildId: string;
  sourceVariantName: string;
  isActive: boolean;
  lastSyncedAt?: string;
  affixCount: number;
  aspectCount: number;
  uniqueCount: number;
  sigilCount?: number;
  runeCount: number;
  paragonBoardCount: number;
}

export interface PresetsListPayload {
  filterPaused?: boolean;
  activePresetName: string;
  presets: PresetSummary[];
}

export type StudioItemRarity =
  | 'common'
  | 'magic'
  | 'rare'
  | 'legendary'
  | 'unique'
  | 'mythic';

export interface StudioSocketDto {
  type: 'gem' | 'rune';
  name: string;
  iconUrl: string;
  effect?: string;
}

export interface StudioAffixDto {
  label: string;
  value?: string | null;
  greater: boolean;
  tempered: boolean;
  masterworkTier: 0 | 1 | 2 | 3;
  matched: boolean;
  missing: boolean;
}

export interface StudioSlotDto {
  slotKey: string;
  slotDisplayName: string;
  side: 'left' | 'right';
  rarity: StudioItemRarity;
  itemName: string;
  itemType: string;
  itemPower: number;
  quality?: number;
  baseStatText?: string;
  flavorText?: string;
  dropSource?: string;
  isCore: boolean;
  iconUrl?: string;
  slotIconUrl?: string;
  sockets: StudioSocketDto[];
  affixes: StudioAffixDto[];
  aspectName: string;
  aspectDescription: string;
  aspectIconUrl?: string;
  transfiguredText: string;
  transfiguredIconUrl?: string;
  horadricText?: string;
  horadricKind?: 'setCount' | 'seal' | '';
  liveState: 'none' | 'matched' | 'partial' | 'missing';
  liveStatus: string;
  liveStatusLabel: string;
  liveMatchFraction: string;
  liveGapText: string;
  recommendedAction: string;
  hasEquipped: boolean;
}

export interface VariantSummaryDto {
  favorite?: boolean;
  id?: string;
  name: string;
  isSelected: boolean;
  presetName: string;
  gearCount: number;
  paragonCount: number;
  warPlanCount: number;
}

export interface CharmItemDto {
  key: string;
  name: string;
  rarity: StudioItemRarity;
  qualityLabel: string;
  itemPower: number;
  iconUrl: string;
  setKey: string;
  affixes: string[];
  isSeal: boolean;
}

export interface CharmSetBonusDto {
  required: number;
  active: boolean;
  description: string;
}

export interface CharmSetDto {
  setKey?: string;
  setName: string;
  charmCount?: number;
  gearBonusCount?: number;
  equippedCount: number;
  bonuses: CharmSetBonusDto[];
}

export interface CharmsSectionDto {
  seal: CharmItemDto | null;
  items: CharmItemDto[];
  sets: CharmSetDto[];
}

export interface RunePairDto {
  ritualName: string;
  ritualDescription: string;
  ritualIconUrl: string;
  invocationName: string;
  invocationDescription: string;
  invocationIconUrl: string;
}

export interface SkillModDto {
  points?: number;
  name: string;
  description: string;
  isMajorVariant: boolean;
}

export interface ActiveSkillDto {
  id: string;
  key: string;
  name: string;
  rank: number;
  iconUrl: string;
  description: string;
  primaryVariant: string;
  mods: SkillModDto[];
}

export interface SkillNodeDto {
  id: string;
  key: string;
  name: string;
  rank: number;
  isActiveSkill: boolean;
  isEquippedBar: boolean;
  category: string;
  iconUrl: string;
  description: string;
  mods: SkillModDto[];
}

export interface SkillGroupDto {
  category: string;
  skills: SkillNodeDto[];
}

export interface SkillLookupDto {
  name: string;
  rank: number;
  description: string;
  category: string;
}

export interface SkillsSectionDto {
  unknownAllocations?: Record<string, number>;
  activeBar: ActiveSkillDto[];
  groups: SkillGroupDto[];
  totalPoints: number;
  skillLookup: Record<string, SkillLookupDto>;
}

export interface ParagonGlyphDto {
  key: string;
  name: string;
  iconUrl: string;
  rank: number;
  maxRank: number;
  effectDesc: string;
  bonusDesc: string;
  legendaryBonusDesc: string;
  socketRow: number;
  socketCol: number;
}

export interface ParagonCellDto {
  row: number;
  col: number;
  key: string;
  name: string;
  description: string;
  rarity: number;
  iconIndex?: number;
  isActive: boolean;
  isSocket: boolean;
  isStart: boolean;
  isGate: boolean;
  inGlyphRadius: boolean;
  statType: 'str' | 'int' | 'dex' | 'will' | 'none';
  statAmount: number;
}

export interface ParagonKeyNodeDto {
  row: number;
  col: number;
  name: string;
  description: string;
  rarity: number;
  isSocket: boolean;
  isGate: boolean;
}

export interface ParagonBoardDto {
  boardKey: string;
  boardName: string;
  index: number;
  rotate: number;
  rotateLabel: string;
  worldX: number;
  worldY: number;
  activeCount: number;
  glyph: ParagonGlyphDto | null;
  cells: ParagonCellDto[];
  keyNodes: ParagonKeyNodeDto[];
}

export interface ParagonSectionDto {
  totalActiveNodes: number;
  boards: ParagonBoardDto[];
}

export interface WarPlanNodeDto {
  index: number;
  id: number;
  x: number;
  y: number;
  isRoot: boolean;
  isJoint: boolean;
  name: string;
  iconUrl: string;
  maxRanks: number;
  allocatedRank: number;
  descByRank: string[];
}

export interface WarPlanEdgeDto {
  node1Index: number;
  node2Index: number;
}

export interface WarPlanTreeDto {
  key: string;
  name: string;
  iconUrl: string;
  budget: number;
  allocatedPoints: number;
  userHistory: number[];
  nodes: WarPlanNodeDto[];
  connections: WarPlanEdgeDto[];
}

export interface WarPlanSectionDto {
  sourceVariantName: string;
  isFallbackPeer: boolean;
  trees: WarPlanTreeDto[];
}

export interface GuideSectionDto {
  id: string;
  title: string;
  scope: string;
  htmlContent: string;
}

export interface GuideDataDto {
  sections: GuideSectionDto[];
}

export interface ExpertiseItemDto {
  key: string;
  name: string;
  iconUrl: string;
  description: string;
  roleLabel: string;
}

export interface ExpertiseSectionDto {
  title: string;
  items: ExpertiseItemDto[];
}

export interface MercenarySectionDto {
  primaryKey: string;
  primaryName: string;
  reinforcementKey: string;
  reinforcementName: string;
  opportunityText: string;
  reinforcementSkillName: string;
  spentSkills: string[];
}

export interface StudioContextDto {
  paragonProgressVariantName?: string | null;
  completedSlots?: string[];
  favorite?: boolean;
  stageId?: string | null;
  filterPaused?: boolean;
  presetName: string;
  activeGlobalPreset: string;
  isFilterSynced: boolean;
  buildId: string;
  buildTitle: string;
  variantName: string;
  classKey: string;
  classShortCode: string;
  className: string;
  classIconUrl?: string;
  paperdollUrl: string;
  overallReadinessPercent: number;
  capturedSlotCount: number;
  activeSlotCount: number;
  variants: VariantSummaryDto[];
  slots: StudioSlotDto[];
  charms: CharmsSectionDto;
  runes: RunePairDto[];
  skills: SkillsSectionDto;
  paragon: ParagonSectionDto;
  warPlan: WarPlanSectionDto;
  guide: GuideDataDto;
  affixChecklist: StudioSlotDto[];
  expertise?: ExpertiseSectionDto | null;
  mercenary?: MercenarySectionDto | null;
}

export interface EquippedAffixDto {
  index: number;
  id: string;
  displayName: string;
  rawText: string;
  value: number;
  isGreater: boolean;
  isTempered: boolean;
  isImplicit: boolean;
  isLowConfidence: boolean;
}

export interface EquippedItemDto {
  slotKey: string;
  itemType: string;
  itemRarity: string;
  itemPower: number;
  isUnique: boolean;
  isPartial: boolean;
  isLocked: boolean;
  aspectOrUniqueId: string;
  aspectOrUniqueName: string;
  affixes: EquippedAffixDto[];
}

export interface SlotDiagnosticDto {
  slotKey: string;
  slotDisplayName: string;
  baseItemType: string;
  status: string;
  statusLabel: string;
  priorityScore: number;
  matchedAffixCount: number;
  targetAffixCount: number;
  matchFractionText: string;
  powerBadgeText: string;
  matchedAffixNames: string[];
  missingAffixNames: string[];
  disposableAffixNames: string[];
  expectedAspectOrUniqueName: string;
  aspectOrUniqueMatched: boolean;
  targetBossName: string;
  targetBossLocation: string;
  targetBossMaterials: string;
  enchantPerRollChancePercent: number | null;
  enchantPoolSize: number;
  recommendedAction: string;
  equippedItem: EquippedItemDto | null;
}

export interface BossFarmSuggestionDto {
  bossName: string;
  location: string;
  materials: string;
  missingUniqueNames: string[];
}

export interface CharacterDiagnosticReportDto {
  presetName: string;
  overallReadinessPercent: number;
  capturedSlotCount: number;
  activeSlotCount: number;
  worstGapSlot: SlotDiagnosticDto | null;
  bestEnchantSlot: SlotDiagnosticDto | null;
  priorityBoss: BossFarmSuggestionDto | null;
  slots: SlotDiagnosticDto[];
}

export interface BuildSectionsDto {
  charms: string;
  skills: string;
  paragon: string;
  warPlans: string;
}

export interface SnapshotDiagnosticsPayload {
  activeProfile: string;
  profiles: string[];
  isCapturing: boolean;
  manualSections?: BuildSectionsDto;
  targetSections?: BuildSectionsDto;
  warPlanProgressCount?: number;
  textReport?: string;
  report: CharacterDiagnosticReportDto;
}

export type AdvisorDetailMode = 'Summary' | 'Comparison' | 'Evidence';
export type AdvisorFocusMode = 'FullBuild' | 'SlotOnly' | 'WarPlansOnly';

export interface AdvisorTurnItem {
  question: string;
  answer: string;
}

export interface AdvisorStateDto {
  profile?: string;
  hasCodex: boolean;
  hasOpenAi: boolean;
  openAiModel: string;
  pages: string[];
  isScanningPages: boolean;
  scanStatus: string;
  pageDrafts: string[];
  manualSections: BuildSectionsDto;
}

export interface AdvisorPromptResultDto {
  prompt: string;
  charCount: number;
  textReport: string;
}

export interface AdvisorAnswerSourceDto {
  title: string;
  url: string;
}

export interface AdvisorAnswerDto {
  text: string;
  sources: AdvisorAnswerSourceDto[];
}

export interface SnapshotSlotUpdatedEvent {
  slotKey: string;
  capturedCount: number;
  timestampUtc: string;
}

export interface CaptureStateChangedEvent {
  isCapturing: boolean;
}

// Phase 2: Presets Share Code, BuildsHub & AffixWorkbench

export interface PresetCreateResult {
  presetName: string;
  list: PresetsListPayload;
}

export interface PresetRenameResult {
  oldName: string;
  newName: string;
  list: PresetsListPayload;
}

export interface PresetDeleteResult {
  deleted: boolean;
  activePresetName: string;
  list: PresetsListPayload;
}

export interface PresetExportCodeResult {
  name: string;
  code: string;
}

export interface PresetImportCodeResult {
  presetName: string;
  affixCount: number;
  aspectCount: number;
  uniqueCount: number;
  sigilCount: number;
  runeCount: number;
  list: PresetsListPayload;
}

export interface CuratedUniqueItemDto {
  id: string;
  name: string;
  source: string;
}

export interface CuratedAspectItemDto {
  id: string;
  name: string;
  slot: string;
  slotName: string;
}

export interface CuratedBuildDto {
  id: string;
  classId: string;
  className: string;
  tier: string;
  title: string;
  summary: string;
  playstyleTags: string[];
  sourceSite: string;
  sourceName: string;
  browseUrl: string;
  uniques: CuratedUniqueItemDto[];
  aspects: CuratedAspectItemDto[];
}

export interface CommunityPortalDto {
  source: string;
  name: string;
  browseUrl: string;
  hint: string;
}

export interface CommunityStageDto {
  id: string;
  name: string;
  gearCount: number;
  affixCount: number;
  paragonCount: number;
  paragonPoints: number;
  presetName?: string | null;
}

export interface CommunityBuildSyncDto {
  status: 'current' | 'updated' | 'failed' | 'busy' | 'unavailable';
  message: string;
  checkedAt?: string | null;
}

export interface LocalCommunityBuildDto {
  url?: string | null;
  sync?: CommunityBuildSyncDto | null;
  stages?: CommunityStageDto[];
  lastStageId?: string | null;
  source: string;
  sourceName: string;
  id: string;
  name: string;
  date: string;
  variants: string[];
}

export interface BuildsHubDataDto {
  dataVersion: string;
  curatedBuilds: CuratedBuildDto[];
  portals: CommunityPortalDto[];
  localBuilds: LocalCommunityBuildDto[];
}

export interface DetectCommunityUrlDto {
  detected: boolean;
  source: string;
  sourceName: string;
  importTarget: string;
  displayId: string;
  originalUrl: string;
}

export interface DownloadCommunityBuildResult {
  activePresetName?: string | null;
  imported: boolean;
  source: string;
  sourceName: string;
  importTarget: string;
  displayId: string;
}

export interface RemoteDataSyncResultDto {
  success: boolean;
  anyFileUpdated: boolean;
  curatedVersion: string;
  message: string;
}

export interface GearSlotMetaDto {
  key: string;
  label: string;
  shortLabel: string;
  iconUrl?: string;
}

export interface ClassMetaDto {
  index: number;
  key: string;
  name: string;
  iconUrl?: string;
}

export interface CatalogAffixDto {
  id: string;
  description: string;
  allowedClasses: number[];
  allowedSlots: string[];
  isTempering: boolean;
  isClassSpecific: boolean;
  isSeasonalCharm?: boolean;
  minimalValue: number;
}

export interface CatalogAspectDto {
  id: string;
  name: string;
  description: string;
  category: string;
  magicType: number;
  iconUrl?: string;
  allowedClasses: number[];
  allowedSlots: string[];
}

export interface CatalogUniqueDto {
  id: string;
  name: string;
  description: string;
  magicType: number;
  iconUrl?: string;
  allowedClasses: number[];
  allowedSlots: string[];
}

export interface CatalogSigilDto {
  id: string;
  name: string;
  description: string;
  type: string;
  tier: string;
  isSeasonal: boolean;
  zone: string;
  iconUrl?: string;
}

export interface CatalogRuneDto {
  id: string;
  name: string;
  description: string;
  runeType: string;
  runeDescription: string;
  overflow: string;
  iconUrl?: string;
}

export interface AffixCatalogDto {
  language: string;
  slots: GearSlotMetaDto[];
  classes: ClassMetaDto[];
  affixes: CatalogAffixDto[];
  aspects: CatalogAspectDto[];
  uniques: CatalogUniqueDto[];
  sigils: CatalogSigilDto[];
  runes: CatalogRuneDto[];
}

export interface PresetRuleEntryDto {
  id: string;
  type: string;
  colorKey: string;
  isGreater: boolean;
  isTempered: boolean;
  isImplicit: boolean;
  isAnyType: boolean;
}

export interface PresetRulesDto {
  presetName: string;
  affixes: PresetRuleEntryDto[];
  aspects: PresetRuleEntryDto[];
  uniques: PresetRuleEntryDto[];
  sigils: PresetRuleEntryDto[];
  runes: PresetRuleEntryDto[];
}

export type WorkbenchCategory = 'affix' | 'aspect' | 'unique' | 'sigil' | 'rune';

export interface EnchantAffixEntryDto {
  idName: string;
  description: string;
  isTempering: boolean;
  exclusionGroup: string;
  isClassSpecific: boolean;
}

export interface EnchantPoolResultDto {
  slotKey: string;
  classIndex: number;
  approximatePerRollChancePercent: number;
  enchantableAffixes: EnchantAffixEntryDto[];
  temperingAffixes: EnchantAffixEntryDto[];
}

// Phase 3: Season Guide, Settings, Telemetry, Trade & Unified Tools / World Events

export interface SeasonRecommendedActionDto {
  id: string;
  title: string;
  summary: string;
  stageLabel: string;
  priorityScore: number;
  dynamicReasonBadge: string;
  actionTarget: string;
}

export interface SeasonRecommendationDto {
  detectedStageKey: string;
  detectedStageLabel: string;
  detectionSourceNote: string;
  completedCount: number;
  totalCount: number;
  completionPercent: number;
  nextBestActions: SeasonRecommendedActionDto[];
}

export interface SeasonMilestoneDto {
  id: string;
  stage: string;
  stageLabel: string;
  category: string;
  title: string;
  summary: string;
  roiTag: string;
  difficulty: string;
  liveEventTrigger: string;
  actionTarget: string;
  completed: boolean;
}

export interface SeasonSystemDossierDto {
  id: string;
  title: string;
  tag: string;
  summary: string;
  steps: string[];
  avoidTip: string;
}

export interface ClassSkillPlanDto {
  classId: string;
  className: string;
  activeSkills: string;
  keyPassive: string;
  glyphOrder: string;
  enchantPriority: string;
  warPlanTips: string;
}

export interface SeasonLootItemDto {
  key: string;
  kind: 'unique' | 'aspect';
  kindLabel: string;
  name: string;
  bossName: string;
  bossLocation: string;
  bossMaterials: string;
  isMythic: boolean;
  acquired: boolean;
  pinned: boolean;
}

export interface SeasonOverviewDto {
  version: string;
  seasonName: string;
  selectedStageOverride: string;
  selectedClassId: string;
  activePresetName: string;
  recommendation: SeasonRecommendationDto;
  milestones: SeasonMilestoneDto[];
  seasonSystems: SeasonSystemDossierDto[];
  skillPlans: ClassSkillPlanDto[];
  lootChecklist: SeasonLootItemDto[];
}

export interface HotkeyBindingDto {
  id: string;
  label: string;
  isEnabled: boolean;
  key: string;
  modifiers: string;
  display: string;
}

export interface SystemPresetOptionDto {
  fileName: string;
  resolution: string;
  config: string;
  status: string;
  tooltipWidth: string;
}

export interface SettingsChoiceDto {
  value: string;
  label: string;
}

export interface SettingsPayloadDto {
  general: {
    selectedAppLanguage: string;
    selectedAffixLanguage: string;
    checkForUpdates: boolean;
    minimizeToTray: boolean;
    launchMinimized: boolean;
    isTopMost: boolean;
    controllerMode: boolean;
    isWorldEventRemindersEnabled: boolean;
  };
  ocr: {
    ocrEngineType: string;
    selectedSystemPreset: string;
    screenCaptureDelay: number;
    overlayUpdateDelay: number;
    thresholdMin: number;
    thresholdMax: number;
    tooltipWidth: number;
    tooltipMaxHeight: number;
    minimalOcrMatchType: number;
    ocrLowConfidenceThreshold: number;
    isAdaptiveCaptureEnabled: boolean;
    isFrameDeduplicationEnabled: boolean;
    isDebugInfoEnabled: boolean;
    debugMode: boolean;
  };
  overlay: {
    overlayFontSize: number;
    selectedOverlayMarkerMode: string;
    selectedSigilDisplayMode: string;
    showCurrentItem: boolean;
    dungeonTiers: boolean;
    isAspectDetectionEnabled: boolean;
    isUniqueDetectionEnabled: boolean;
    isRuneDetectionEnabled: boolean;
    isTemperedAffixDetectionEnabled: boolean;
    isSocketDetectionEnabled: boolean;
    isTradeOverlayEnabled: boolean;
    isJunkScreeningEnabled: boolean;
    junkScreeningMinAffixMatches: number;
    isItemPowerLimitEnabled: boolean;
    itemPowerLimit: number;
    isMinimalAffixValueFilterEnabled: boolean;
    isCrossClassRadarEnabled: boolean;
    isEnchantLiveHintEnabled: boolean;
    isMultiBuildModeEnabled: boolean;
    isPerformanceMonitorEnabled: boolean;
  };
  hotkeys: HotkeyBindingDto[];
  systemPresets: SystemPresetOptionDto[];
  availableAppLanguages: SettingsChoiceDto[];
  availableAffixLanguages: SettingsChoiceDto[];
  availableOcrEngines: SettingsChoiceDto[];
}

export interface FarmingHistoryRecordDto {
  startedAt: string;
  endedAt: string;
  durationSeconds: number;
  lapCount: number;
  inspectedItems: number;
  keeperItems: number;
  uniqueItems: number;
  junkItems: number;
  presetName: string;
}

export interface OcrFeedbackSampleDto {
  folderName: string;
  path: string;
  note: string;
  itemType: string;
  itemPower: number;
  ocrEngine: string;
  affixCount: number;
  hasScreenshot: boolean;
}

export interface TelemetrySnapshotDto {
  ocrEngine: string;
  farming: {
    isRunning: boolean;
    elapsedSeconds: number;
    elapsedText: string;
    lapCount: number;
    averageLapSeconds: number;
    inspectedItems: number;
    keeperItems: number;
    uniqueItems: number;
    junkItems: number;
    keepersPerHour: number;
    history: FarmingHistoryRecordDto[];
  };
  performance: {
    isRecording: boolean;
    sampleCount: number;
    currentCpuPercent: number;
    averageCpuPercent: number;
    p95CpuPercent: number;
    currentRamMb: number;
    maxRamMb: number;
    ocrSampleCount: number;
    ocrP50Ms: number;
    ocrP95Ms: number;
    csvFilePath: string;
    recentCpuSamples: number[];
    recentOcrLatencies: number[];
  };
  feedbackCount: number;
  feedbackRootDir: string;
  recentFeedbackSamples: OcrFeedbackSampleDto[];
}

export interface TradeItemAffixDto {
  id: string;
  description: string;
  isGreater: boolean;
}

export interface TradeItemEntryDto {
  index: number;
  itemType: string;
  itemTypeName: string;
  value: string;
  affixes: TradeItemAffixDto[];
}

export interface TradeListPayloadDto {
  enabled: boolean;
  slots: { key: string; label: string }[];
  items: TradeItemEntryDto[];
}

export interface WorldEventEntryDto {
  kind: 'helltide' | 'worldboss' | 'legion';
  isActive: boolean;
  isSoon: boolean;
  remainingSeconds: number;
  countdownText: string;
  nextBoundaryUtc: string;
  detail: string;
}

export interface WorldEventsPayloadDto {
  serverUtc: string;
  remindersEnabled: boolean;
  helltide: WorldEventEntryDto;
  worldBoss: WorldEventEntryDto;
  legion: WorldEventEntryDto;
}

export interface ComparedAffixLineDto {
  affixId: string;
  displayText: string;
  value: number;
  isTargetMatch: boolean;
  isGreater: boolean;
  isTempered: boolean;
  isImplicit: boolean;
}

export interface ComparedItemSlotDto {
  itemType: string;
  itemPower: number;
  isUnique: boolean;
  capturedAt: string;
  affixes: ComparedAffixLineDto[];
}

export interface CompareStatePayload {
  captureMode: string;
  slotA: ComparedItemSlotDto | null;
  slotB: ComparedItemSlotDto | null;
  verdict: {
    scoreA: number;
    scoreB: number;
    deltaPercent: number;
    winnerKey: string;
    headline: string;
    detailReason: string;
    enchantTip: string;
  };
}

export interface BossPartyMemberDto {
  index: number;
  name: string;
  summonsPaid: number;
  remainingSets: number;
}

export interface BossPartyStatePayload {
  state: {
    bossName: string;
    totalRuns: number;
    mythicDrops: number;
    currentTurnIndex: number;
    canUndo: boolean;
    members: BossPartyMemberDto[];
  };
  reportText: string;
}

export interface RuneCraftEntryDto {
  runeId: string;
  displayName: string;
  roleTag: string;
  ownedCount: number;
  disposition: string;
  dispositionLabel: string;
  adviceText: string;
}

export interface RunewordCraftReportDto {
  totalTrackedRunes: number;
  ownedTrackedRunes: number;
  missingTrackedRunes: number;
  safeCraftableCopies: number;
  threeToOneBatches: number;
  entries: RuneCraftEntryDto[];
}

export type OverlayToolWindowTarget =
  | 'quickHud'
  | 'paragonOverlay'
  | 'lootGuide'
  | 'lootChecklist'
  | 'bossParty'
  | 'itemComparison'
  | 'runewordCraft';

export interface OverlayRuntimeStateDto {
  isEnabled: boolean;
  isScreencaptureLocked: boolean;
  overlayMarkerMode: string;
  isQuickHudOpen: boolean;
  isParagonOverlayOpen: boolean;
  isLootGuideOpen: boolean;
}

export interface OverlayOpenToolResult {
  opened: string;
  state: OverlayRuntimeStateDto;
}

export interface OverlayFeedbackResult {
  success: boolean;
  summary: string;
  sampleFolder: string;
}
