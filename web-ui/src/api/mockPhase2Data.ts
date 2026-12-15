import type {
  AffixCatalogDto,
  BuildsHubDataDto,
  CatalogAffixDto,
  EnchantPoolResultDto,
  PresetRuleEntryDto,
  PresetRulesDto,
} from './types';

export function createMockHubData(): BuildsHubDataDto {
  return {
    dataVersion: 's16-v1',
    curatedBuilds: [
      {
        id: 'sorc-lightning-spear',
        classId: 'sorc',
        className: '巫师',
        tier: 'S+',
        title: '闪电矛 · 极速清图',
        summary: '围绕分裂能量威能与风暴利角构建全屏连锁闪电，兼顾高频冷却与高暴击倍率，适合速刷梦魇与深坑冲层。',
        playstyleTags: ['速刷', '冲层', '刷首领'],
        sourceSite: 'D2Core',
        sourceName: '暗黑核',
        browseUrl: 'https://www.d2core.com/d4/builds',
        uniques: [
          { id: '1HFocus_Unique_Sorc_100', name: '破碎冬镜', source: '格里戈利' },
          { id: 'Ring_Unique_Sorc_102', name: '塔·拉夏的虹彩戒环', source: '督瑞尔' },
          { id: 'Chest_Unique_Sorc_100_x2', name: '无限法衣', source: '瓦尔申' },
        ],
        aspects: [
          { id: 'legendary_sorc_121_x2', name: '分裂能量威能', slot: 'amulet', slotName: '项链' },
          { id: 'legendary_sorc_124_x2', name: '风暴利角威能', slot: 'gloves', slotName: '手套' },
          { id: 'legendary_generic_063', name: '心如止水威能', slot: 'ring', slotName: '戒指' },
        ],
      },
      {
        id: 'barb-mighty-throw',
        classId: 'barb',
        className: '野蛮人',
        tier: 'S+',
        title: '威猛投掷 · 压制爆发',
        summary: '利用丑陋私生子之盔与拉玛兰迪放大怒气与压制伤害，配合先祖回响稳定击杀高难首领。',
        playstyleTags: ['冲层', '刷首领'],
        sourceSite: 'D4Builds',
        sourceName: 'D4Builds',
        browseUrl: 'https://d4builds.gg/',
        uniques: [
          { id: 'Helm_Unique_Barb_101_x2', name: '丑陋私生子之盔', source: '齐尔领主' },
          { id: '1HSword_Unique_Barb_101', name: '拉玛兰迪的杰作', source: '督瑞尔' },
        ],
        aspects: [
          { id: 'legendary_barb_041', name: '先祖回响威能', slot: 'amulet', slotName: '项链' },
          { id: 'legendary_barb_014', name: '无尽怒火威能', slot: 'gloves', slotName: '手套' },
        ],
      },
      {
        id: 'spiritborn-quill',
        classId: 'spiritborn',
        className: '魂灵师',
        tier: 'S',
        title: '飞羽凌空 · 闪避流',
        summary: '高频触发锐羽飞散并叠加屏障护盾，兼具超高速移速与大范围清场效率。',
        playstyleTags: ['速刷', '开荒'],
        sourceSite: 'Maxroll',
        sourceName: 'Maxroll',
        browseUrl: 'https://maxroll.gg/d4/build-guides',
        uniques: [
          { id: '2HQuarterstaff_Unique_Spirit_01', name: '凯佩莱克之杖', source: '安达莉尔' },
        ],
        aspects: [
          { id: 'legendary_spirit_010', name: '回旋锐羽威能', slot: 'ring', slotName: '戒指' },
        ],
      },
    ],
    portals: [
      {
        source: 'D2Core',
        name: '暗黑核',
        browseUrl: 'https://www.d2core.com/d4/builds',
        hint: '国服直连推荐 · 点开任意配装页即可自动识别并一键导入',
      },
      {
        source: 'D4Builds',
        name: 'D4Builds',
        browseUrl: 'https://d4builds.gg/',
        hint: '全球主流 BD 站 · 进入具体配装详情页后自动亮起导入按钮',
      },
      {
        source: 'Maxroll',
        name: 'Maxroll',
        browseUrl: 'https://maxroll.gg/d4/build-guides',
        hint: '权威攻略站 · 点开攻略里的 Planner 模拟器链接即可秒速直连导入',
      },
      {
        source: 'Mobalytics',
        name: 'Mobalytics',
        browseUrl: 'https://mobalytics.gg/diablo-4/builds',
        hint: '高端流派与主播合集 · 打开配装页或作者主页即可识别导入',
      },
      {
        source: 'InfinityBuilds',
        name: 'InfinityBuilds',
        browseUrl: 'https://infinitybuilds.gg/en/builds',
        hint: '新锐配装站 · 进入任意流派详情页即可识别并一键导入',
      },
    ],
    localBuilds: [
      {
        source: 'D2Core',
        sourceName: '暗黑核',
        id: '25I3',
        name: '【暗黑咩】S16 暴风雪/电球/陨石',
        date: '2026-12-13',
        variants: ['暴风雪日常终局', '无暗金开荒版', '深坑冲层版'],
      },
    ],
  };
}

export function createMockAffixCatalog(): AffixCatalogDto {
  const slots = [
    { key: 'helm', label: '头盔', shortLabel: '头' },
    { key: 'chest', label: '胸甲', shortLabel: '胸' },
    { key: 'gloves', label: '手套', shortLabel: '手' },
    { key: 'pants', label: '裤子', shortLabel: '裤' },
    { key: 'boots', label: '靴子', shortLabel: '鞋' },
    { key: 'amulet', label: '项链', shortLabel: '链' },
    { key: 'ring', label: '戒指', shortLabel: '戒' },
    { key: 'weapon', label: '武器', shortLabel: '武' },
    { key: 'ranged', label: '远程', shortLabel: '远' },
    { key: 'offhand', label: '副手', shortLabel: '副' },
  ];

  const classes = [
    { index: 0, key: 'sorc', name: '巫师' },
    { index: 1, key: 'druid', name: '德鲁伊' },
    { index: 2, key: 'barb', name: '野蛮人' },
    { index: 3, key: 'rogue', name: '游侠' },
    { index: 4, key: 'necro', name: '死灵' },
    { index: 5, key: 'spiritborn', name: '灵巫' },
    { index: 6, key: 'paladin', name: '圣骑士' },
    { index: 7, key: 'warlock', name: '术士' },
  ];

  const coreAffixes: CatalogAffixDto[] = [
    {
      id: 'CoreStat_Intelligence',
      description: '智力 +[90 - 110]',
      allowedClasses: [0, 4, 7],
      allowedSlots: ['helm', 'chest', 'gloves', 'pants', 'boots', 'amulet', 'weapon', 'offhand'],
      isTempering: false,
      isClassSpecific: true,
      minimalValue: 0,
    },
    {
      id: 'Cooldown_Reduction',
      description: '冷却时间缩短 [6.0 - 8.5]%',
      allowedClasses: [0, 1, 2, 3, 4, 5, 6, 7],
      allowedSlots: ['helm', 'amulet', 'offhand'],
      isTempering: false,
      isClassSpecific: false,
      minimalValue: 0,
    },
    {
      id: 'Crit_Chance',
      description: '暴击几率 +[6.0 - 8.0]%',
      allowedClasses: [0, 1, 2, 3, 4, 5, 6, 7],
      allowedSlots: ['gloves', 'amulet', 'ring', 'offhand'],
      isTempering: false,
      isClassSpecific: false,
      minimalValue: 0,
    },
    {
      id: 'Attack_Speed',
      description: '攻击速度 +[7.5 - 9.0]%',
      allowedClasses: [0, 1, 2, 3, 4, 5, 6, 7],
      allowedSlots: ['gloves', 'amulet', 'ring'],
      isTempering: false,
      isClassSpecific: false,
      minimalValue: 0,
    },
    {
      id: 'Max_Life',
      description: '生命上限 +[700 - 950]',
      allowedClasses: [0, 1, 2, 3, 4, 5, 6, 7],
      allowedSlots: ['helm', 'chest', 'gloves', 'pants', 'boots', 'ring', 'weapon', 'offhand'],
      isTempering: false,
      isClassSpecific: false,
      minimalValue: 0,
    },
    {
      id: 'Tempered_Sorc_LightningSpear_Cd',
      description: '闪电矛冷却缩减 +[12.5 - 18.0]%',
      allowedClasses: [0],
      allowedSlots: ['amulet', 'ring'],
      isTempering: true,
      isClassSpecific: true,
      minimalValue: 0,
    },
  ];

  // Generate 1,050 realistic affixes to stress-test virtual scroll in Vitest/browser
  const allAffixes: CatalogAffixDto[] = [...coreAffixes];
  const statPrefixes = ['暴击伤害', '易伤伤害', '压制伤害', '幸运一击几率', '移动速度', '全元素抗性', '护甲总值', '技能等级'];
  for (let i = 0; i < 1044; i++) {
    const classIdx = i % 8;
    const slotKey = slots[i % slots.length].key;
    const label = statPrefixes[i % statPrefixes.length];
    allAffixes.push({
      id: `Mock_Affix_${i}`,
      description: `${label} #${i + 1} +[${10 + (i % 15)} - ${25 + (i % 20)}]%`,
      allowedClasses: i % 3 === 0 ? [classIdx] : [0, 1, 2, 3, 4, 5, 6, 7],
      allowedSlots: [slotKey, slots[(i + 1) % slots.length].key],
      isTempering: i % 5 === 0,
      isClassSpecific: i % 3 === 0,
      minimalValue: 0,
    });
  }

  return {
    language: 'zhCN',
    slots,
    classes,
    affixes: allAffixes,
    aspects: [
      {
        id: 'legendary_sorc_121_x2',
        name: '分裂能量威能',
        description: '闪电矛命中敌人时迸发出额外电弧，造成 [45 - 65]% 基础伤害。',
        category: '攻击',
        magicType: 1,
        allowedClasses: [0],
        allowedSlots: ['gloves', 'amulet', 'ring', 'weapon', 'offhand'],
      },
      {
        id: 'legendary_generic_063',
        name: '心如止水威能',
        description: '站立不动每秒使你的伤害提高 [8 - 10]%，最多叠加至 [24 - 30]%。',
        category: '攻击',
        magicType: 1,
        allowedClasses: [0, 1, 2, 3, 4, 5, 6, 7],
        allowedSlots: ['gloves', 'amulet', 'ring', 'weapon'],
      },
      {
        id: 'legendary_barb_041',
        name: '先祖回响威能',
        description: '投掷与核心技能有 [40 - 60]% 几率召唤先祖重击目标。',
        category: '攻击',
        magicType: 1,
        allowedClasses: [2],
        allowedSlots: ['gloves', 'amulet', 'ring', 'weapon', 'ranged'],
      },
    ],
    uniques: [
      {
        id: '1HFocus_Unique_Sorc_100',
        name: '破碎冬镜',
        description: '施放寒冰球时额外凝聚冰冻与闪电共鸣，缩短冷却时间。',
        magicType: 2,
        allowedClasses: [0],
        allowedSlots: ['offhand'],
      },
      {
        id: 'Helm_Unique_Generic_002',
        name: '谐角之冠（军帽）',
        description: '获得 20% 伤害减免，且所有技能等级 +4。',
        magicType: 4,
        allowedClasses: [0, 1, 2, 3, 4, 5, 6, 7],
        allowedSlots: ['helm'],
      },
    ],
    sigils: [
      {
        id: 'Sigil_SiroccoCavern',
        name: '热风洞穴',
        description: '密集近战怪物布局，极适合快速刷取雕文经验。',
        type: 'sigil',
        tier: 'S',
        isSeasonal: true,
        zone: '凯基斯坦',
      },
      {
        id: 'Sigil_MercysReach',
        name: '慈悲之触',
        description: '双走廊环形结构，精英密度较高。',
        type: 'sigil',
        tier: 'A',
        isSeasonal: false,
        zone: '破碎群峰',
      },
    ],
    runes: [
      {
        id: 'Rune_Bac',
        name: '巴克 (Bac)',
        description: '移动 5 米获得 50 份供品。',
        runeType: '仪式',
        runeDescription: '移动 5 米获得 50 份供品。',
        overflow: '供品溢出时无额外衰减。',
      },
      {
        id: 'Rune_Kry',
        name: '克里 (Kry)',
        description: '消耗 300 份供品，施放灵巫召唤聚怪旋风。',
        runeType: '祈愿',
        runeDescription: '聚拢周围敌人并造成短暂昏迷。',
        overflow: '增加聚怪半径。',
      },
    ],
  };
}

export function createMockPresetRules(presetName: string): PresetRulesDto {
  const affixes: PresetRuleEntryDto[] = [
    {
      id: 'CoreStat_Intelligence',
      type: 'helm',
      colorKey: 'green',
      isGreater: true,
      isTempered: false,
      isImplicit: false,
      isAnyType: false,
    },
    {
      id: 'Cooldown_Reduction',
      type: 'amulet',
      colorKey: 'gold',
      isGreater: true,
      isTempered: false,
      isImplicit: false,
      isAnyType: false,
    },
    {
      id: 'Crit_Chance',
      type: 'ring',
      colorKey: 'green',
      isGreater: false,
      isTempered: false,
      isImplicit: false,
      isAnyType: false,
    },
  ];
  return {
    presetName,
    affixes,
    aspects: [
      {
        id: 'legendary_sorc_121_x2',
        type: 'amulet',
        colorKey: 'orange',
        isGreater: false,
        isTempered: false,
        isImplicit: false,
        isAnyType: false,
      },
    ],
    uniques: [
      {
        id: 'Helm_Unique_Generic_002',
        type: '',
        colorKey: 'purple',
        isGreater: false,
        isTempered: false,
        isImplicit: false,
        isAnyType: false,
      },
    ],
    sigils: [],
    runes: [
      {
        id: 'Rune_Bac',
        type: 'rune',
        colorKey: 'purple',
        isGreater: false,
        isTempered: false,
        isImplicit: false,
        isAnyType: false,
      },
    ],
  };
}

export function createMockEnchantPool(slotKey: string, classIndex: number, query: string): EnchantPoolResultDto {
  const baseEnchant = [
    { idName: 'CoreStat_Intelligence', description: '智力 +[90 - 110]', isTempering: false, exclusionGroup: '主属性组（同类互斥）', isClassSpecific: true },
    { idName: 'Crit_Chance', description: '暴击几率 +[6.0 - 8.0]%', isTempering: false, exclusionGroup: '暴击属性组', isClassSpecific: false },
    { idName: 'Attack_Speed', description: '攻击速度 +[7.5 - 9.0]%', isTempering: false, exclusionGroup: '攻速组', isClassSpecific: false },
    { idName: 'Cooldown_Reduction', description: '冷却时间缩短 [6.0 - 8.5]%', isTempering: false, exclusionGroup: '冷却缩减组', isClassSpecific: false },
    { idName: 'Max_Life', description: '生命上限 +[700 - 950]', isTempering: false, exclusionGroup: '生命与回复组', isClassSpecific: false },
  ];
  const baseTemper = [
    { idName: 'Tempered_Sorc_LightningSpear_Cd', description: '闪电矛冷却缩减 +[12.5 - 18.0]%', isTempering: true, exclusionGroup: '冷却缩减组', isClassSpecific: true },
  ];
  const q = query.trim().toLowerCase();
  const enchantableAffixes = q ? baseEnchant.filter((e) => e.description.toLowerCase().includes(q)) : baseEnchant;
  const temperingAffixes = q ? baseTemper.filter((e) => e.description.toLowerCase().includes(q)) : baseTemper;
  const effective = Math.max(2, enchantableAffixes.length - 2);
  return {
    slotKey,
    classIndex,
    approximatePerRollChancePercent: Math.round(Math.min(100, (2 / effective) * 100) * 10) / 10,
    enchantableAffixes,
    temperingAffixes,
  };
}
