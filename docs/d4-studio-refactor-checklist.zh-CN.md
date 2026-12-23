# D4 Studio 正式重构验收清单

基准文件为 `D:\tmp\D4-Prototype\D4-Studio.html`。已通过 SHA-256 对照交接文档，并在 Windows Chrome 打开。原型总览、原版总览及八个工作区入口已走查。正式程序的验收记录见下表。

| 工作区或流程 | 确认版入口与原有能力 | 正式数据与实现 | 验收 |
| --- | --- | --- | --- |
| 全局导航 | 八个入口、Ctrl+K、折叠、窗口控制和工具 | `AppShell.vue`、`app.*`、`tools.*` | 双尺寸八个入口已打开并截屏。系统热键待实测 |
| BD 大厅 | 方案库分组、预览阶段、部分导入、指定起始阶段、启动、分享、重命名和删除 | `BuildsHubView.vue`、`BuildsHubRpcHandler.cs`、本地社区原稿和真实预设 | 已用 Windows 隔离库检查浏览、仅导入、重复跳过、删除取消和启动 |
| 过滤 | 启动后联动目标构筑，暂停与恢复，删除当前阶段后暂停 | `PresetsRpcHandler.cs`、`SettingsD4.cs`、`OverlayHandler.cs` | 正式程序重启恢复已验证。游戏浮层待实测 |
| 目标构筑总览 | 纸娃娃、物品详情、技能、附魔、护身符、符文、巅峰、阶段及原版总览 | `OverviewTab.vue`、`D4Inspect.vue`、`BuildsRpcHandler.cs`、录制快照 | 双尺寸截图已对照，窄窗装备与符文等浮层已实测 |
| 目标构筑技能 | 动作条、投入分支、各分支说明、职业机制 | `BuildSkills`、`SkillsTab.vue`、暗黑核技能目录 | 25I3 共 254 点技能分支，未出现未知映射 |
| 目标构筑巅峰 | 总览与单盘、缩放、拖动、旋转、定位、点数和进度 | `D4ParagonCanvas.vue`、`BuildParagon` | 42 张盘的全局坐标、旋转及选中节点已核对 |
| 目标构筑战争计划 | 玩法树、节点等级、个人进度、佣兵 | `WarPlanTab.vue`、`builds.saveWarPlanProgress` | 双尺寸截图已记录，深入操作待核验 |
| 目标构筑攻略 | 富文本、技能速查 | `GuideTab.vue`、原文与技能目录 | 双尺寸截图已记录，深入操作待核验 |
| 目标构筑词缀清单 | 目标装备与词缀、实装差异 | `AffixChecklistTab.vue`、构筑和快照诊断 | 25I3 共 485 条词缀，数值尚未逐字人工复核 |
| 我的构筑 | 角色档案、装备录制、诊断、扫描及确认 | `CompareAiTab.vue`、`LiveSnapshotDrawer.vue`、`snapshot.*` 与 `advisor.*` | 双尺寸截图已记录，游戏联动待实测 |
| 词缀工作台 | 分类和部位筛选、搜索、规则编辑、附魔池 | `AffixWorkbenchView.vue`、`affixes.*` | 双尺寸截图已记录，深入操作待核验 |
| 赛季指南 | 赛季进度、系统及职业速查、掉落清单 | `SeasonGuideView.vue`、`season.*` | 双尺寸截图已记录，深入操作待核验 |
| 刷图监控 | 秒表、性能采样、OCR 反馈、历史 | `TelemetryView.vue`、`ocr.*` | 双尺寸截图已记录，游戏内帧时间待实测 |
| 交易监控 | 筛选、编辑、游戏内标框 | `TradeView.vue`、`trade.*` | 双尺寸截图已记录，游戏联动待实测 |
| 系统设置 | 即时保存、语言、快捷键、预设和识别选项 | `SettingsView.vue`、`settings.*` | 双尺寸截图已记录，DPI 和系统热键待实测 |

## Windows 隔离验收

- 运行目录为 D:\tmp\diablo4-review\studio-refactor-20261223。运行入口为 D4Companion.exe，截图位于同目录的 screenshots。截图内容区尺寸为 1398×858 和 898×578，对应外框 1400×860 和 900×580。
- 25I3 十阶段共 97 件装备、485 条词缀、42 张巅峰盘和 254 点技能分支。无钻石心电球终局为 10 件、50 条、5 盘、263 点。逐盘对照了坐标、旋转和全部已选节点。
- Windows WebView2 从本地缓存导入 10 个阶段约 153 ms。十次阶段切换含一次预设列表读取，约 31–122 ms。900×580 下从移入到浮卡出现，符文 136 ms、雕文 139 ms、技能 147 ms、封印 148 ms、装备 205 ms。五项均在视口内，装备这次抽样慢于交接目标。
- D4Builds、Maxroll、InfinityBuilds 和 Mobalytics 各走通一个缓存阶段的导入。实时网站重抓取、各职业特有字段以及游戏内录制、过滤和性能仍需单独验收。
- npm run check 通过 26 项测试，包含静态规范和组件画廊。

## 宝石效果更正

正式版按宝石类型、02 至 09 品阶和镶嵌部位取值。无瑕的赫拉迪姆黄宝石在武器或法器上为 32%[x] 闪电伤害，在防具上为 +150 智力，在首饰上为 +4,375 闪电抗性。红宝石对应 32%[x] 火焰与神圣伤害、+150 力量和 +4,375 火焰抗性。[暴雪 3.0 更新说明](https://news.blizzard.com/en-us/article/24271857/diablo-iv-patch-notes-3-0) · [宝石目录](https://topmeta.gg/zh/diablo-4/gems/)
- 宝石回归后 Windows NUnitLite 通过 178 项测试。用 25I3「无钻石心电球终局」核对了头盔、主手、副手、项链和两枚戒指的宝石说明。旧版 InfinityBuilds 缓存的灵巫职业也已在正式宿主复查。
