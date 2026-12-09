# Diablo4Companion 界面设计规范（暗黑破坏神 IV × 战网融合体系）

本规范是 Diablo4Companion 的统一设计体系（Design System）与工程落地标准，覆盖 **UI 视觉、界面架构、动效体系、交互与无障碍** 四大支柱，适用于所有窗口、工作区页面、独立工具窗、浮层和模态对话框。

---

## 一、双源风格提炼与融合原则

Diablo4Companion 是一款面向《暗黑破坏神 IV》玩家的桌面伴侣工具。单纯照搬游戏内重装饰界面会导致高频配装、检索与设置任务变得拥挤沉重；单纯照搬通用扁平工具则会失去暗黑系列的沉浸质感。因此，本体系采用 **“暗黑 4 给材质与情绪，战网客户端给架构与效率”** 的双源融合策略：

### 1. 从《暗黑破坏神 IV》提炼的视觉基因（材质、情绪、语义）
- **明暗层次与材质**：以黑曜石画布（Obsidian `#090A0D` / `#0D0F14`）、深石墨石板（`#14171F`）和冷锻铁细边（`#262B36`）构筑现代暗黑哥特基调；摒弃浑浊棕褐，改用克制的冷暗黑曜石底面搭配微弱顶光与 10% 细内描边建立现代桌面质感。
- **克制的色彩叙事**：骨白（`#F1ECE1`）承载主要信息，冷灰（`#949AA8`）承载辅助信息，暗金（`#D4AF63`）专用于焦点、激活指示与属性图标，地狱血红（`#C92428 → #7A1216`）专用于主操作按钮、左侧导航激活红条与高危操作。
- **装备与词条语义优先**：类别与稀有度通过文字+局部强调色表达，不以高饱和色块污染大面积背景；完成状态同时用勾号与文字反馈。 [暴雪界面与输入设计说明](https://news.blizzard.com/en-us/article/23308274/diablo-iv-quarterly-updatefebruary-2020)
- **原创装饰与标题电影感**：大标题保留轻微哥特衬线感，横幅插画采用原创中世纪拱廊、锻炉、石雕与余烬，左侧留暗确保实时 WPF 文字对比度；游戏原图与官方徽记仅作研究参考。

### 2. 从战网客户端（Battle.net）提炼的工程基因（架构、效率、桌面纪律）
- **清晰的桌面壳层（Desktop Shell）**：紧凑自定义标题栏承载高频快捷入口（刷装清单、掉落速查、应用菜单），左侧采用 **战网式黑曜石侧边导航栏（`168 DIP`，`UiRailNavTab`）** 承接六大主工作区，激活项配 3px 猩红左侧滑动指示条与暗金微光边框；右侧内容区采用模块化多栏面板（`CornerRadius="6"`），配 8px 极简悬浮圆角滚动条。
- **4 级表面海拔阶梯（Elevation Ladder）**：放弃逐行 `DropShadowEffect` 堆叠，改用亮度递增的 4 级表面（L0 窗口底面 → L1 工作区面板 → L2 卡片/列表项/输入槽 → L3 模态浮层与气泡），每级靠 1 DIP 边界线与微弱顶部高光区分，既还原战网的干净利落，又保证 WPF 虚拟化列表的高帧率。
- **战网式高密度工具排版**：正文、列表与控件全面采用系统无衬线字体（`Segoe UI, Microsoft YaHei UI`），全部计数、坐标、词条数值与进度强制使用等宽数字（`Typography.NumeralAlignment="Tabular"`），确保多行扫读垂直对齐。
- **高效桌面交互纪律**：支持命令式搜索（`Ctrl+F`）、状态徽章（Status Badge）、悬停/聚焦即显的行内微操作按钮、即时保存的设置行与统一的键盘全流程可达（Tab / 方向键 / Enter / Space / Esc）。
- **精准克制的微动效**：战网式快速响应（120–180ms 状态反馈与页签切入）叠加暗黑式沉稳浮层入场（280ms 缓出位移），零弹跳、零循环粒子、零阻塞点击。

### 3. 暗黑破坏神 IV 官方多界面原型体系与映射

《暗黑破坏神 IV》在统一的黑曜石×暗金×猩红大框架下，针对不同玩法场景设计了高度差异化、却共享同一套视觉语法的子界面。本设计体系完整提炼其核心界面原型，并一对一映射到 Diablo4Companion：

| 官方界面原型 | 视觉与色彩特征 | 核心布局与控件 | 交互与动效规则 | Companion 对应模块 |
| --- | --- | --- | --- | --- |
| **铁匠 / 回火与精造（Blacksmith）** | 深黑石板 + 右侧余烬火光横幅；回火冰蓝 `#69B3E7`、精造暗金 `#D9B166` | 左槽位选择与当前配装、右配方/词条目录 | 选中槽位点亮猩红余烬底光+顶金线；词条编辑即时反馈重复与状态 | `AffixView`（配装工作台） |
| **角色装备栏（Paperdoll）** | 10 装备部位高对比剪影；6 大品质色边框（白/蓝/黄/橙/暗金/神话紫） | 固定 5×2 部位网格，右上角等宽计数 | 悬停提亮至骨白、选中点亮亮金剪影与猩红底光；键盘方向键/Tab 直达 | `AffixView` 装备槽、`SetAffixView` |
| **秘术师 / 附魔与力量法典（Occultist）** | 传奇炽橙 `#F08C32` 强调威能与法典；暗金与猩红对比旧/新词条 | 顶部词条身份卡 + 部位勾选矩阵 + 太古/固有/回火状态勾选 | 状态变更即时反馈；重复项就地以 `UiError` 标红提示，Esc 取消 | `SetAffixView`、威能目录 |
| **商人 / 交易（Vendor & Trade）** | 暗金估值右对齐，当前物品与目标物品分卡对照 | 顶部主操作「添加物品」+ 次操作「交易设置」，下方卡片流 | 行内悬停显隐编辑/移除微按钮，估价与词缀支持快速筛选 | `TradeView`、`AddTradeItemView`、`TradeConfigView` |
| **噩梦地下城与徽记（Nightmare Sigils）** | 正面翡翠绿 `#5EC485`、负面警示红 `#E85A5A`、地下城评级徽章 | 顶部 4 项原生徽记筛选按钮 + 评级右键菜单 + 保留/避开模式切换 | 列表图标直接使用暗黑 4 原生徽记图腾；评级点击循环切换 | `AffixView` 徽记页、`SigilConfigView` |
| **天梯 / 试炼场与赛季旅程（Gauntlet & Journey）** | 顶部拱廊档案插画、进度条暗金填充、已获得勾号确认 | 左栏预设/筛选/目标清单，右栏进度与掉落档案详情，双栏独立滚动 | 勾选可逆并本地即时落盘；由清单跳速查后保留返回入口与原定位 | `LootGuideWindow`、`LootChecklistView` |
| **魔盒 / 符文之语（Horadric Cube & Runes）** | 仪式符文亮金 `#F0D496` × 祈请符文炽橙 `#E89A54` 双色区分 | 顶部双符文类型筛选 + 52 枚独立古符文石刻图腾列表 | 每枚符文绑定唯一稳定 ID 几何石刻，支持多配装合并与色彩标记 | `AffixView` 符文页、`ImportAffixPresetView`、`MultiBuildConfigView` |
| **战争计划 / 巅峰盘（War Plan & Paragon）** | 坐标网格、节点高亮暗金、高密度等宽数字 | 左控制栏 + 右等比缩放预览画布（或紧凑参数表单） | 数值微调即时生效，预览 ROI 框选不重绘位图 | `DashboardView`、`ParagonConfigView` |
| **储物箱（Stash）** | 紧凑顶部多页签分类 + 颜色标记 + 命令式快速过滤 | 顶部搜索框带 `Ctrl+F` 键帽提示 + 8 职业专属色边筛选瓦片 + 虚拟化列表 | `Ctrl+F` 聚焦全选、全选一次刷新、滚动条 8px 悬浮不占位 | 预设管理、全分类虚拟化目录 |
| **设置界面（Options）** | 左黑曜石导航轨 + 中高对比左名右控行 + 右独立详情说明栏 | 三栏结构，右侧随悬停/键盘焦点实时切换当前选项说明与预设健康度 | 所有更改即时生效并在页脚提示；危险重置确认默认聚焦取消 | `SettingsView` 及全部 `*ConfigView` |

### 4. 官方 6 大品质色、8 大职业色与词缀语义色矩阵

| 类别 | 名称 | 色值 Token / Hex | 应用场景 |
| --- | --- | --- | --- |
| **装备品质** | 普通 / 魔法 / 稀有 | `UiRarityCommon` `#F5F2EB` · `UiRarityMagic` `#6E9EF2` · `UiRarityRare` `#F2D857` | 物品名与稀有度短铭牌 |
| **装备品质** | 传奇 / 暗金 / 神话 | `UiRarityLegendary` `#F08C32` · `UiRarityUnique` `#E6C07B` · `UiRarityMythic` `#B573F2` | 威能标题（传奇橙）、暗金标题（圣沙金）、神话暗金（紫晶） |
| **词缀语义** | 进攻/暴击/攻速 | 图标 `#F06A5E` · 底槽 `#33191B` · 边线 `#8C3639` | 伤害、暴击、攻速、力量等进攻词缀徽章 |
| **词缀语义** | 防御/护甲/抗性/屏障 | 图标 `#69B3E7` · 底槽 `#1C2A38` · 边线 `#3E6385` | 减伤、护甲、抗性、格挡、屏障、强固等防御词缀徽章 |
| **词缀语义** | 生命/治疗 | 图标 `#E85A6B` · 底槽 `#30161B` · 边线 `#853140` | 最大生命、击杀回血、治疗加成等词缀徽章 |
| **词缀语义** | 通用/冷却/资源/移速 | 图标 `#F0C86E` · 底槽 `#2B2317` · 边线 `#7A6136` | 冷却缩减、资源、移速、幸运一击、技能等级等词缀徽章 |
| **8 大职业** | 巫师 / 德鲁伊 / 野蛮人 / 游侠 | `#5C9BE6` · `#7FB356` · `#D45542` · `#B070D6` | 顶部职业筛选按钮边线 + 词条右侧 24×24 职业徽章 |
| **8 大职业** | 死灵 / 灵巫 / 圣骑士 / 术士 | `#6BB8C9` · `#4BC495` · `#E8C460` · `#D4558A` | 顶部职业筛选按钮边线 + 词条右侧 24×24 职业徽章 |

### 5. 社区工具参考
- **职业与装备栏**：对照实机职业营地和装备栏，职业筛选排在搜索下方，采用紧凑的图标+名称+选中菱形，窄窗口自动换行。 [实机职业选择画面](https://caniplaythat.com/2023/07/18/diablo-iv-accessibility-review/) · [实机装备栏画面](https://www.pcgamer.com/games/rpg/diablo-4s-new-chaos-armor-is-a-card-game-inspired-response-to-criticisms-over-boring-seasonal-powers/)
- **配装工作台**：参考 D4Builds 固定装备槽与 Mobalytics 装备/词缀分区，词缀页的职业按钮、类别页签和搜索各占独立层级，「追踪设置」入口跨类别固定。 [D4Builds 配装规划器](https://d4builds.gg/build-planner/) · [Mobalytics 配装规划器](https://mobalytics.gg/diablo-4/planner/builds)
- **词条列表**：参考暗黑核把普通词条、太古词缀、回火和威能标记排在行左侧，属性图标紧贴文字，职业徽章与编辑入口靠右。 [暗黑核配装与词条截图](https://www.vgover.com/news/152686) · [配装操作说明](https://news.17173.com/content/11272024/205410314.shtml)

---

## 二、UI 视觉规范与 Design Tokens

所有颜色、画刷与字体统一定义在 [JournalPalette.xaml](../D4Companion/Styles/JournalPalette.xaml)，所有控件模板统一定义在 [JournalControls.xaml](../D4Companion/Styles/JournalControls.xaml)。**禁止在视图中硬编码 `White`、`Red`、`Orange`、`LightGray`、`DimGray`、`#666666` 等散落色值**，必须引用语义 Token。

### 1. 表面海拔与色彩 Token

| 海拔/语义角色 | Token 键名 | 默认基准值 | 用途说明 |
| --- | --- | --- | --- |
| L0 极暗底面 | `UiObsidianColor` / `UiPressed` | `#0B0A09` | 窗口最暗边缘、深凹槽、按下底色 |
| L0 窗口画布 | `UiCanvasColor` / `UiWindowSurface` | `#12100E`（径向微光） | 窗口与导航底层暖黑画布 |
| L1 工作区面板 | `UiSlateColor` / `UiPanelSurface` | `#1A1715`（微渐变） | 栏位容器、列表与详情背景 |
| L2 抬升表面/卡片 | `UiInset` / `UiCardElevated` | `#231E1A` / `#28221D` | 列表卡片、标题栏底面、输入底槽、徽章底色 |
| L3 模态浮层 | `UiDialogSurface` / `UiBackdrop` | `#30241C → #12100E` | 对话框面板与深色遮罩（83% 不透明度） |
| 锻铁边框 | `UiBorder` / `UiPanelEdge` | `#3A332C` / 顶亮渐变 | 面板与控件外框 |
| 输入框边线 | `UiInputEdge` | `#766658` | 文本框、下拉框、数值框与勾选槽默认边框 |
| 金铜内描边 | `UiInnerEdge` | `#2ED4AF73`（18%） | 浮层、面板标题底线、按钮内高光 |
| 渐隐金线 | `UiRule` | `#00→#97→#00 C29B57` | 对话框标题分割线、底部页脚顶线、按钮底光 |
| 主要文字 | `UiInk` | `#E6DEC8` | 骨白，标题、物品名、正文（对比度 ≥ 4.5:1） |
| 次要文字 | `UiMuted` | `#A89F91` | 部位、类别、辅助说明、占位水印 |
| 暗金强调 | `UiBronze` / `UiAction` | `#C29B57` | 属性/来源图标、激活指示线、焦点框、重要数值 |
| 焦点高亮 | `UiFocus` | `#DFC393` | 键盘焦点边框、已勾选图标强调 |
| 悬停与选中 | `UiHover` / `UiSelected` | `#2E251F` / `#362922` | 列表行、按钮与通用控件的低饱和交互态 |
| 当前页签/主操作 | `UiActiveTabFace` / `UiPrimaryFace` | `#3D0A0A` / `#792322 → #32100F` | 激活页签底面、主操作深红内渐变 |
| 高危操作 | `UiDanger` / `UiDangerHover` | `#8B1E1E` / `#B52626` | 删除预设等不可逆操作按钮 |
| 警告/错误文字 | `UiError` | `#ECA99C` | 保存失败、重复词缀、覆盖警告、快捷键冲突 |
| 状态语义（战网式） | `UiStatusSuccess` / `UiStatusInfo` / `UiStatusWarning` | `#6FA87A` / `#6E9EC2` / `#D9A654` | 运行中/已就绪、提示信息、注意状态指示点与短徽章 |

### 2. 字体、间距与圆角栅格

- **字体族**：
  - 标题（`UiHeadingFont`）：`Georgia, SimSun, Microsoft YaHei UI`，仅用于窗口/面板/对话框标题与主导航页签，赋予克制的暗黑电影感。
  - 正文与控件：`Segoe UI, Microsoft YaHei UI`，强制 `TextOptions.TextFormattingMode="Display"` 与 `Typography.NumeralAlignment="Tabular"`。
  - 等宽日志/色值：`Consolas, Microsoft YaHei UI`。
- **字号阶梯（DIP）**：`11`（角标/微标签）· `12`（辅助说明/行内徽章）· `13`（标准正文/控件/设置行）· `15–16`（面板标题/卡片主名）· `18–20`（对话框与主工作区标题）。
- **间距基准（4/8 DIP 栅格）**：控件内紧凑间距 `4–6`，同组控件间距 `8`，面板栏间距 `10–12`，窗口/对话框外边距 `14–16`。
- **圆角纪律**：工作区面板采用 `6 DIP`、对话框采用 `8 DIP`、按钮/输入框/页签/卡片行采用 `4–5 DIP`、开关轨道与状态徽章采用 `10 DIP` 胶囊圆角，在现代战网利落感与暗黑冷硬质感之间取得平衡。

### 3. 基础组件库与样式字典

| 控件类型 | Style / Resource Key | 外观规范 | 交互与使用场景 |
| --- | --- | --- | --- |
| 工作区面板 | `UiWorkspacePanel` | L1 渐变底面 + `UiPanelEdge` 1px 边框 | 主界面与分栏容器，禁止额外加逐行阴影 |
| 面板标题栏 | `UiWorkspaceHeader` | 锻铁渐变底面 + 金铜内描边底线，最小高 `34 DIP` | 左侧放 `UiHeading`，右侧放本栏操作按钮或状态徽章 |
| 主操作按钮 | `UiPrimaryButton` | 深红渐变、暗金细边、骨白字、左侧图标、悬停扫光 | 每视图/对话框最多 1 个主操作（如打开清单、添加项、完成） |
| 次操作按钮 | `UiButton` / `UiIconButton` | 锻铁渐变、锻铁外框、细内描边，悬停边线提亮至暗金 | 常规操作、取消、管理预设、打开子设置 |
| 行内微操作按钮 | `UiCompactActionButton` | 26–28 DIP 方形锻铁按钮，悬停亮金边，支持键盘焦点 | 列表行内编辑、移除、外链、加减项（全面替代 `ToolBar.ButtonStyleKey`） |
| 危险操作按钮 | `UiDangerButton` / `UiDangerDialogButton` | 血红底 + 暗金细边 | 删除预设、清空/重置等高危确认 |
| 导航页签 | `UiNavigationTabs` / `UiNavigationTab` | 横向排布，激活态深红底 + 底部 2px 暗金滑动指示线 | 主窗口一级导航、导入弹窗与设置弹窗二级分组 |
| 职业与状态筛选 | `UiClassTile` / `UiIconToggle` / `UiFilterRadio` | 方形窄边，图标 + 名称 + 选中勾共同表意 | 多选职业筛选、清单状态筛选 |
| 文本与搜索输入 | `UiTextBox`（及隐式 `TextBox` 增强） | 焦黑底槽、`UiInputEdge` 边框，悬停/聚焦切换暗金边 | 预设命名、搜索过滤、交易估值输入 |
| 开关与复选框 | `mah:ToggleSwitch`（隐式重写） / `UiSquareCheck` | 方形轨道与滑块，开启时暗金滑块+勾选图标 | 追踪开关、浮层选项、清单进度勾选 |
| 列表项与卡片行 | `UiJournalListItem` / `UiCardRow` | 透明/L2 底面 + 左侧 2px 暗金选中指示条，零 `DropShadowEffect` | 词条目录、交易项、仪表盘源列表、多配装列表 |
| 状态徽章 | `UiStatusBadge` | L2 底面 + 1px 细边 + 11–12 DIP 短文本/计数 | 显示状态、快捷键组合、计数、版本号或覆盖提示 |
| 设置行 | `UiSettingRow` | 左栏标题+次级说明，右栏控件，聚焦时外框亮暗金 | 所有配置类对话框的统一行结构 |
| 对话框页脚 | `UiSettingsFooter` | 顶部渐隐金线 `UiRule`，左放即时保存说明，右放次/主操作按钮 | 所有模态对话框的统一底部操作区 |
| 空状态提示 | `UiWorkspaceEmpty` | 居中 `UiMuted` 换行文字，不拦截点击 | 列表为空或尚未截图时给出明确指引 |

---

## 三、界面与信息架构规范

### 1. 桌面壳层（MainWindow）
- **标题栏（高 `38 DIP`）**：左侧显示应用标题与当前版本；右侧采用战网式紧凑命令区，固定放置「刷装清单」（主按钮）、「掉落速查」（次按钮）与「应用菜单」（设置/Wiki/GitHub/赞赏）。
- **一级导航栏（最小高 `42 DIP`）**：独占一行，包含配装（Affixes）、仪表盘（Dashboard）、交易（Trading）、日志（Logging）、调试（Debug）、设置（Settings）六个工作区；页签支持图标、标题与未读/异常角标。
- **窗口尺寸规范**：默认 `1220 × 742 DIP`，最小 `740 × 480 DIP`；窄窗口与低高度窗口下优先压缩非核心装饰并折叠筛选项，保证核心列表视区可用。

### 2. 六大主工作区
- **配装工作台（`AffixView`）**：左栏常驻当前预设与可展开预设管理、固定顺序装备槽（带部位追踪计数）及下方已追踪列表；右栏依次放置搜索、可折叠职业筛选、类别页签和虚拟化词条目录。
- **仪表盘（`DashboardView`）**：左栏为缩略图源管理面板（搜索/新建输入 + 清晰卡片列表，选中项用左侧暗金指示条与文字强调，而非纯橙色文字）；右栏顶部为战网式分组工具栏（开关/刷新 + Source/Destination ROI 坐标网格），下方为等比缩放预览画布与统一空态提示。
- **交易（`TradeView`）**：单面板头部放「交易设置」与「添加交易物品（主操作）」，内容区用 `UiJournalListItem` 展示当前识别物品与期望交易卡片，右侧对齐估值与行内编辑/移除微按钮。
- **日志（`LoggingView`）**：单面板头部放标题与「清空日志」，主体使用虚拟化等宽字体列表。
- **调试（`DebugView`）**：左栏为工具参数控制面板（分组清晰的开关、快捷抓图/导出/刷新微按钮与数值参数），右栏为实时识别图与性能图表区。
- **设置（`SettingsView`）**：采用暗黑 4 实机风格与战网工具结合的 **三栏架构**（左：分类导航；中：左名右控的选项列表；右：随悬停/键盘焦点实时更新的详情与预设健康度面板）。

### 3. 独立工具窗与模态对话框家族
- **刷装手册（`LootGuideWindow` / `LootChecklistView`）**：默认 `940 × 666 DIP`（最小 `640 × 470 DIP`）。双栏独立滚动，清单支持「全部 / 待获得 / 已获得」筛选，跳转速查后提供返回入口并定位回原目标。
- **设置类对话框**（词缀/威能/符印/暗金/符文/浮层/颜色/快捷键/交易/巅峰/多配装/手柄）：统一使用 `CustomDialog` 锻铁金边壳层、`UiSettingRow` 行结构、`UiSettingsFooter` 底部操作区与 Esc 关闭支持。
- **命名与导入类对话框**（新建/重命名预设、导入预设、社区配装下载进度）：统一采用 `UiNavigationTabs` 分组、标准 `UiTextBox` 与 `UiError` 内联警告（覆盖提示不用刺眼纯红）、统一「取消 / 完成（主操作）」页脚顺序。

### 4. 词条图标与数据映射
- 词条图标由游戏数据决定：普通词缀按稳定属性 ID 区分暴击、攻速、冷却、生命等含义，威能按游戏类别，暗金按装备部位，符印和符文按各自类型。候选项与已追踪项沿用同一映射，普通词缀无匹配 ID 时使用中性菱形。回火等状态使用独立标记，图标旁始终有文字。

---

## 四、动画与微交互规范（Motion System）

动效的目标是 **提供空间连续性与操作确认感**，绝不喧宾夺主，绝不拖慢高频操作。所有动效集中托管在 [UiMotion.cs](../D4Companion/Views/UiMotion.cs) 与 [JournalControls.xaml](../D4Companion/Styles/JournalControls.xaml)。

### 1. 标准时长与缓动矩阵

| 动效类别 | 时长 | 缓动曲线（CSS / WPF KeySpline） | 动画属性 | 典型场景 |
| --- | --- | --- | --- | --- |
| 勾选与微状态确认 | `140–150 ms` | `cubic-bezier(0.25, 0.1, 0.25, 1)` | `Opacity` | 复选框勾选、状态点切换 |
| 页签指示线滑入 | `160 ms` | `cubic-bezier(0.25, 0.1, 0.25, 1)` | `TranslateTransform.X` (`-12 → 0`) + `Opacity` | 主导航与二级页签切换 |
| 页面/详情切入 | `160 ms` | `cubic-bezier(0.16, 1, 0.3, 1)` | `Opacity` (`0.76 → 1`) | Tab 内容区、设置详情、速查详情 |
| 按钮金属扫光 | `180 ms` | `cubic-bezier(0.25, 0.1, 0.25, 1)` | 渐变 `TranslateTransform.X` (`-1 → 1.2`) | 主/次按钮悬停扫光 |
| 弹窗/浮层退场 | `180 ms` | `cubic-bezier(0.4, 0, 1, 1)` | `Opacity` (`1 → 0`) | 模态对话框关闭 |
| 弹窗/浮层入场 | `280 ms` | `cubic-bezier(0.16, 1, 0.3, 1)` | `Opacity` (`0 → 1`) + `TranslateTransform.Y` (`8 → 0`) | `CustomDialog`、`MessageDialog` 入场 |
| 进度变化 | `160 ms` | `cubic-bezier(0.25, 0.1, 0.25, 1)` | `ScaleTransform.ScaleX` | 刷装清单完成进度条 |

### 2. 性能与无障碍红线
- **合成层限定**：仅动画化 `Opacity` 与 `RenderTransform`（位移/缩放），禁止动画化 `Width`、`Height`、`Margin` 等触发布局重排的属性。
- **非阻塞原则**：数据更新与状态切换立即生效，不等待动画结束再响应下一次点击或按键。
- **减弱动效合规**：所有代码与 XAML 动效必须检查 `SystemParameters.ClientAreaAnimation`；当 Windows 关闭窗口动画时直接切换至终态。
- **游戏旁浮层静止原则**：游戏叠加浮层（Overlay / Thumbnail）保持完全静止。严禁循环粒子、持续呼吸闪烁、实时模糊（BlurEffect）或靠动画定时刷新静态内容。

---

## 五、交互与无障碍规范

### 1. 键盘导航矩阵
核心工作流必须在无鼠标环境下完整可达：
- **`Ctrl + F`**：在配装工作台与刷装手册中聚焦搜索框并全选已有文本。
- **`Tab` / `Shift + Tab`**：按视觉从左到右、从上到下顺序流转；模态对话框内启用 `KeyboardNavigation.TabNavigation="Cycle"`，焦点不逃逸至底层窗口。
- **`↑` / `↓`**：浏览词条目录、列表项与设置选项。
- **`Space`**：切换开关、复选框、职业筛选与清单勾选状态（切换后保留焦点）。
- **`Enter`**：打开选中词缀编辑器、打开物品掉落来源或确认表单提交。
- **`Esc`**：关闭当前模态对话框、取消快捷键录入或退出编辑且保留原配置。

### 2. 按钮、表单与安全确认
- **操作层级明确**：对话框页脚统一为「次操作（如取消）在左，主操作（如完成）在右」；若配置项即时保存，页脚左侧以 `UiMuted` 文字明确提示，右侧仅保留主操作「完成」。
- **危险操作防护**：删除预设、重置最低值等不可逆操作必须弹窗说明具体影响范围（如受影响的预设名与清单进度），并使用 `UiMotion.CreateDestructiveConfirmation`，将默认键盘焦点锁定在「取消」。
- **快捷键录入安全**：录入组合键期间暂停 Companion 的全局热键监听，完成、取消或按 Esc 后立即恢复；无效组合与冲突组合就地以 `UiError` 提示。
- **颜色与图标无障碍**：所有图标按钮必须配备 `ToolTip` 与 `AutomationProperties.Name`；提示延迟统一约 `100 ms`；禁止仅靠颜色区分状态（需辅以图标、勾号、边框或文字说明）。

### 3. 重点场景补充规则
- **配装工作台**：低高度窗口将职业筛选折叠在一行并显示启用数量，展开后逐项调整；全选只刷新一次列表和保存一次设置。
- **追踪设置**：符印模式显示「保留所选词缀」和「避开所选词缀」；选项说明紧贴选项名称下方，控件右对齐。
- **浮层与颜色设置**：浮层设置分为显示、物品标记、识别与性能四页；图标位置同时显示 X 与 Y 数值；颜色设置每项带色块、十六进制色值与编辑入口。

---

## 六、交付检查与实机验证记录

### 交付检查清单
1. 在 Windows 实际查看默认尺寸（`1220 × 742` / `940 × 666`）和最小尺寸（`740 × 480` / `640 × 470`），检查简中长物品名换行、空预设、无来源、键盘焦点环和关闭 Windows 动画后的行为。
2. 对改动涉及的高频操作记录数据量、样本数、P50 与 P95 耗时，优先覆盖开页、切预设、勾选保存、速查跳转与弹窗打开，并说明测量的布局、磁盘和渲染范围。
3. 游戏内性能需在前台实机对比浮层开关，独立记录 CPU、游戏帧时间、截图与 OCR 耗时；桌面窗口响应数据不代替游戏内性能指标。

### 2026-12-07 Windows 验证

主窗口检查了 1150 × 625 和 740 × 480 DIP。刷装手册检查了 880 × 640 和 640 × 470 DIP。验证了设置的键盘焦点提示、词缀重复提示与 Esc 关闭，以及清单勾选、跳转速查和返回原目标。关闭 Windows 动画后，清单冒烟测试、空预设、无来源和简中长装备名换行均通过。

清单计时在 Windows 上直接驱动 WPF 控件。每项预热三次。样本包含数据更新和同步布局，勾选包含本地进度副文件写入。计时在动画完成及屏幕合成前结束。

| 操作 | 样本数 | 2 套预设，每套 20 项 P50 / P95 | 40 套预设，每套 80 项 P50 / P95 |
| --- | ---: | ---: | ---: |
| 重开清单 | 20 | 28.19 / 38.43 ms | 30.20 / 35.74 ms |
| 切换预设 | 25 | 14.76 / 25.04 ms | 12.44 / 18.31 ms |
| 勾选并保存 | 25 | 4.92 / 7.39 ms | 4.76 / 7.63 ms |
| 保留筛选条件时跳转速查 | 25 | 34.01 / 53.67 ms | 42.58 / 69.78 ms |

两组预设文件分别为 19,169 和 1,502,963 字节。词缀与威能页签交替切换另测 10 次，经 Windows UI Automation 发起选择并读取选中状态，P50 为 213.7 ms，P95 为 357.9 ms。游戏内帧时间、截图与 OCR 性能待单独实机测量。

### 2026-12-08 Windows 验证

新版默认尺寸为主窗口 1220 × 742 DIP、刷装手册 940 × 666 DIP。最小尺寸分别为 740 × 480 和 640 × 470 DIP。使用 Windows UI Automation 选择可见词条并用键盘打开编辑器，检查了装备槽添加和移除、Esc 关闭、设置焦点说明，以及刷装清单到速查的往返与进度保存。

清单仍用两组预设数据直接驱动 WPF 控件。计时包括数据更新与同步布局，保存包含本地副文件写入。每项预热三次，统计截至动画完成及屏幕合成前。

| 操作 | 样本数 | 2 套预设，每套 20 项 P50 / P95 | 40 套预设，每套 80 项 P50 / P95 |
| --- | ---: | ---: | ---: |
| 重开清单 | 20 | 26.57 / 39.41 ms | 27.17 / 36.44 ms |
| 切换预设 | 25 | 20.67 / 28.85 ms | 21.78 / 36.58 ms |
| 勾选并保存 | 25 | 5.29 / 7.07 ms | 5.95 / 7.14 ms |
| 带筛选条件跳转速查 | 25 | 35.20 / 47.71 ms | 29.01 / 62.33 ms |

最终版使用真实 WPF 窗口在 Windows 离屏渲染。主窗口最小尺寸下，标题区为 50 DIP，词条目录的可滚动视区为 112 DIP。使用 917 条无筛选词缀，预热三次后各测 20 次。按名称搜索并更新同步布局的 P50 / P95 为 17.89 / 25.04 ms，切换词缀与威能页签为 35.42 / 49.25 ms。计时不含屏幕合成与游戏内帧时间。

追踪设置在 1220 × 742 和 740 × 480 DIP 的 Windows 窗口内检查。验证了五类设置的行说明、开关保存、Esc 关闭、符印模式切换，以及取消重置保留旧值、确认后清除最低值。最小窗口使用 917 条词缀，经 Windows UI Automation 打开词缀设置，预热三次后测 20 次，从调用到「完成」按钮进入可视树的 P50 / P95 为 62.39 / 93.07 ms。计时不含进场动效完成或屏幕合成。

浮层设置与颜色设置在两种尺寸下离屏复核。最小窗口中，浮层四页的简中选项均可见，色值预览支持已有自定义颜色。验证了颜色的取消、Esc 与关闭动画时的确认保存，也检查了搜索命令和职业筛选计数。折叠筛选后，最小窗口的词条视区从 112 增到 151 DIP。各预热三次后，用 Windows UI Automation 开启设置各 20 次。浮层设置从调用到「完成」进入可视树的 P50 / P95 为 101.09 / 122.16 ms，颜色设置为 74.19 / 123.42 ms。两组均不含进场动画完成及屏幕合成。

快捷键设置在 1220 × 742 和 740 × 480 DIP 的 Windows 窗口内离屏复核。验证了八项快捷键的说明、按键录入、无效与冲突组合拦截、取消、Esc、关闭退场动效时保存，以及启用和停用。最小窗口预热三次后，用 Windows UI Automation 打开快捷键设置 20 次，从调用到「完成」按钮进入可视树的 P50 / P95 为 98.09 / 181.85 ms。录入测试使用窗口内输入事件，并检查全局快捷键暂停和恢复的请求。Windows 全局触发与游戏内动作待实机验证。

### 2026-12-09 Windows 验证（Phase 1 & 2 收尾与首启空数据修复）

在 Windows 上从非程序目录（`D:\tmp`）冷启动自包含发布包 `D:\Diablo4Companion-zh-CN\D4Companion.exe`，验证了默认尺寸（`1220 × 742`）与最小尺寸（`740 × 480`）窗口，以及全套 20 项 Windows 原生 NUnit 单元测试（20/20 通过）。

- **首启数据与中文体验**：空配置首启自动识别中文系统并写入 `zh-CN` / `zhCN`，自动生成「默认配装 · 巫师示例」并持久化 3 件已固定刷装目标；日志零异常。即使删除全部预设，右侧五大词条目录仍完整可见并支持搜索筛选，仅禁用「添加到预设」动作并展示轻量提示条。
- **实时 Windows UI Automation 观测耗时（含布局与子窗创建）**：
  - 词缀 / 威能 / 徽记 / 暗金 / 符文五大页签经 UIA 切换（含 120 ms 稳定等待）：`184–196 ms`。
  - 首次点击「刷装清单」打开 `刷装手册`（含首次加载掉落目录与 7 条目标渲染）：`775 ms`。
  - 从清单打开「刷装迷你浮层」（3 件固定目标按督瑞尔 / 格里戈利 / 瓦尔申自动归组，显示入口与门票材料）：`198 ms`。
- **配装大厅（方案 C）与导入预设弹窗验收**：
  - 左侧导航新增「配装大厅」，切入加载 8 大职业 9 套精选流派卡片与详情：`423–532 ms`（含 300 ms 稳定等待）。
  - 切入「网站内嵌浏览」懒加载 Edge WebView2 并直连 `https://www.d2core.com/d4/builds` 完成初始化：`2579 ms`（占位层自动隐藏，日志零异常，5 站 URL 自动检测单测 10/10 与精选库全职业 ID 校验 1/1 全部通过，总计 31/31 通过）。
  - 「导入预设」7 页签已消除双地球图标、补全字段标签/空态引导并统一 `UiSettingsFooter` 页脚。
- **Phase 3 验收（世界事件计时器 + 短码分享 + 样式模块化拆分）**：
  - `JournalControls.xaml` 已拆分为 `JournalInputs` / `JournalButtons` / `JournalCards` / `JournalNavigation` / `JournalDialogs` 5 个职责字典，冷启动零 XAML 异常。
  - 左侧底部 `WorldEventDock` 实时渲染地狱狂潮、世界首领与军团倒计时（实测可见 `39:08` / `阿煞巴 2:44:08` / `24:08`），点击弹出无边框置顶迷你条 `WorldEventOverlayWindow` 耗时 `628 ms`。
  - 配装短码 `D4C1:` 编解码与世界事件调度器全部纳入测试，Windows 原生单测 **38/38 通过**。
- **Phase 4 五项功能 + 铃铛图标修复验证**：
  - 修复 `WorldEventDock` 提醒铃铛按钮与 `LootChecklistView` 置顶图标在 `UiIconToggle` 下的空框拉高缺陷：改用 `UiCompactActionButton`（`MinHeight=0`）与 `UiToggle`，Windows 实机检查默认尺寸 `1220×742` 与最小尺寸 `760×520` 下 `ReminderToggle` 与 `PopoutMiniBarButton` 均稳定对齐为 `26×22`。
  - 新增秘术师「附魔与回火词缀池助手」窗口 `EnchantPoolWindow`（默认 `860×600`，支持 `Esc` 关闭、部位/职业过滤与互斥分组概率估算），实测首次打开耗时 `1066 ms`，实时加载头盔常规附魔池 `79` 条（单洗出目标约 `2.6%`）与回火池 `39` 条。
  - 多配装命中提示、冗余装备筛查横幅、交易估价摘要/市集联动、`d4-loot-filter-v1` 原生过滤规则导出均完成实装并通过 Windows 原生单测 **43/43**。
- **Phase 4.5 角色装备快照与离线升级诊断验证**：
  - 新增「角色装备快照与离线升级诊断」窗口 `CharacterSnapshotWindow`（默认 `980×660`，最小 `720×500`，支持 `Esc` 关闭、零内存读取复用 `TooltipDataReadyMessage` 录制全身 10–12 部位并落盘 `Config/CharacterSnapshot.json`）。
  - Windows 实机检查默认尺寸 `980×660` 与最小尺寸 `720×500` 布局无重叠裁切，首次打开耗时 `476–690 ms`，空快照成型度显示 `0%`，录制开关状态实时切换正常；Windows 原生单测 **46/46 通过**。
- **窗口图标与两层配装同步验证**：
  - 修复 `MainWindow` / `LootGuideWindow` / `EnchantPoolWindow` / `CharacterSnapshotWindow` 显式 `Icon="pack://application:,,,/Images/app.ico"` 与 `biSizeImage=0` Win32 DIB 头规范；Windows 实机对运行中主窗 HWND 调用 `WM_GETICON` 验证 `ICON_BIG`（`32×32` 中心 `RGB(239,63,34)`）与 `ICON_SMALL`（`16×16` 中心 `RGB(227,59,35)`）均已生效。
  - 配装大厅接入云端数据热更新（`DataVersionBadge` 实时显示 `赛季数据 s16-v1` + `CloudSyncButton`），配装工作台预设栏新增 `SyncPresetButton`（绑定 5 大社区站及精选流派来源并保留刷装进度），Windows 原生单测 **49/49 通过**。
- **Phase 4.8 三引擎 OCR + 内置性能监控 + 一键复盘采集 + 静默刷图统计验证**：
  - 保留原默认 `Tesseract` 引擎为默认项（未删改），新增 `Windows 原生 WinRT OCR` 与离线 `PaddleOCR v5 ONNX`（内置 16MB `ch_PP-OCRv5_rec_mobile.onnx`，内嵌完整字典，Windows CPU 实测精准识别中文词缀），叠加简中空格与全角标点清洗 `OcrTextNormalizer`。
  - 新增静默「刷图收益计时、内置性能监控与 OCR 复盘」窗口 `FarmingTelemetryWindow`（默认 `920×640`，最小 `700×480`，零语音输出）：Windows 实机首次打开耗时 `547 ms`，并已将副标题调整至标题行下方全宽自动换行消除与计时器重叠；内置 CPU/内存/OCR 耗时监控自动写入 `Logging/perf_ingame.csv`，全局快捷键 `Ctrl+Shift+F8` 一键保存原屏图+提示框裁剪图+`ocr_result.json` 到 `Logging/OcrFeedback/`；Windows 原生单测 **54/54 通过**。
  - 重打包 `app.ico` / `tray.ico` 为纯 32-bit DIB BMP（`16/24/32/48/64/128` 零非标 PNG 帧）修复 Win11 任务栏图标显示，并新增游戏内免切屏置顶快捷控制面板 `InGameQuickPanelWindow`（`Ctrl+Shift+F9`，`332×366`，首次呼出耗时 `365 ms`）。
  - 将 OCR 识别引擎、世界事件桌面提醒、内置性能监控及新增快捷键（`Ctrl+Shift+F8` / `Ctrl+Shift+F9`）统一收归至左侧 `SettingsView` 与 `HotkeysConfigView`，精简 `FarmingTelemetryWindow` 为纯状态展示+一键跳转设置（实机验证跳转生效），并增加首启按主屏物理高度自动匹配 4K/2K/1080p 预设逻辑（本机已预装并验证切换 `2160p_HSF` 4K HDR 预设）。
- **Phase 4.9 赛季成长路线与全能养成指南验证**：
  - 左侧导航新增「赛季指南」（`SeasonGuideSection`）三页签工作区：页签 1「下一步做啥 & 进度清单」（动态 Top 3 最高性价比行动卡 + 17 项分阶段可勾选里程碑，支持一键跳转装备快照/刷装手册/附魔词缀池）、页签 2「8 职业技能 / 雕文 / 洗词缀 / 战争计划速查」、页签 3「卡奈魔盒 / 战争计划 / 泰瑞尔 / 狂潮 / 附魔回火防砖五大机制百科」，并接入 `RemoteDataSyncService` 支持云端 `SeasonGuide.json` 热更新。
  - Windows 实机 UIA 检查默认尺寸 `1220×742` 与最小尺寸 `760×520` 布局无重叠裁切（`MIN_NO_CLIP=True`）：首次切入「赛季指南」耗时 `621 ms`（含 180 ms 稳定等待，自动显示 `赛季进度 0/17（0%）` 与 `1–60 级 · 极速开荒期`），切换「技能与雕文」页签耗时 `315 ms`（含 120 ms 等待），切换「赛季机制百科」耗时 `342 ms`（含 120 ms 等待）；Windows 原生单测 **57/57 通过**。
  - **Windows 11 任务栏图标彻底根治（[WindowIconHelper.cs](../D4Companion/Helpers/WindowIconHelper.cs)）**：修复 WPF 注册 `HwndWrapper` 窗口类 `GCLP_HICON=0` 导致冷启动重负载时 `explorer.exe` 拉取 `WM_GETICON` 超时并锁死默认白图标的竞态缺陷；新增进程 `AppUserModelID` + 从 `#32512` 资源原生注入 `GCLP_HICON`/`GCLP_HICONSM`（`≥48px` 高清）+ `ContentRendered`/`ApplicationIdle` 二次推送信令。在 Windows 11 任务栏实机连续冷启动 3 次像素采样验证，`Shell_TrayWnd` 对应按钮中心色稳定为血红灵魂石 `RGB(236,55,31)`（`3/3 PASS`）。
  - **独立 Pro 模型双轨代码审查与加固验收**：修复 `InGameQuickPanelWindow` 3 项开关在 `UiSquareCheck` 下文字不可见（实机核验 `QUICK_HUD_VISIBLE_LABELS=8`，`336×364`）与 `DragMove` 异常防护、`MainWindow` 左侧导航栏在 `MinHeight=480` 下补齐 `ScrollViewer` 防遮挡、`SeasonGuideView` 新增 1 秒原地 `MM:SS` 倒计时同步与快照/预设订阅彻底解决与 `WorldEventDock` 倒计时不同步、`SettingsView`「操作与快捷键」右侧留白 `29px` 无截断，以及后端 4K `FrameFingerprint` 零 LOH 逐行采样、`OcrFeedbackRecorder` 惰性抓屏消除每帧 33MB 克隆、`PaddleOcrOnnxEngine` 双重检查锁与回退、`ScreenProcessHandler` 任务竞态、`OcrHandler` 全角数字防崩与多项线程锁/原子写入加固。
- **Phase 4.10 & 4.11（#1–#8 八项高爽感与硬核提效功能 + 赛季指南按钮修复）验证**：
  - 修复 `SeasonGuideView` 顶部 3 张卡片 `UiPrimaryButton` 传入字符串 `Tag` 导致图标区留白错位与文案歧义：改为 `PackIconMaterialKind.Check` + `DataContext` 传参 +「标记完成」（实测按钮 `97×27` 居中对齐），同时移除卡片简介固定 `MaxHeight` 彻底消除文字裁切（间距 `9px`）。
  - 实装并实机验收全部 8 项新功能：① 跨职业值钱胚子防误拆雷达（云端热更新 `ValuableCrossClassAffixes.json` + 浮层金边并屏蔽「可分解」）、② `ItemComparisonWindow`（`900×590`，打开 `330 ms`）、③ `BossPartyTrackerWindow`（`368px` 置顶 AA 车队条，打开 `349 ms`）、④ `CustomFontPresetBuilder`（`设置 → 系统预设` 一键生成中/大字体 `zhCN` 模板）、⑤ `ParagonOverlayWindow`（`410×500` 可调透明度 8 职业 5 盘跟点窗，打开 `338 ms`）、⑥ `EnchantDecisionEvaluator`（悬停差 1 条毕业实时显示部位池与单洗概率）、⑦ `PitPaceTrackerService`（集成进 `FarmingTelemetryWindow` 换装前/后提速百分比对比）、⑧ `RunewordCraftWindow`（`880×600` 符文 3 合 1 缺口扫描，打开 `327 ms`）；Windows 原生单测 **64/64 通过**。
- **游戏内实机性能**：内置性能采样器（`Logging/perf_ingame.csv`）与一键 OCR 复盘采集（`Ctrl+Shift+F8`）已就绪，具体游戏内实战 CPU/帧时间与三引擎对比精度待今晚前台进游戏记录后写入。

---

## 七、原创图稿资产记录

### 刷装手册图稿
[拱廊档案室](../D4Companion/Images/Menu/loot-journal-archive.png)使用内置 ImageGen 生成。生成提示词如下。

> Use case: stylized-concept. Create a wide original backdrop for the short masthead of a dark gothic fantasy desktop loot journal. A weathered medieval archive with a tall broken pointed stone arch and two very faint amber candle embers, concentrated only on the far right around the middle horizontal band. Old-master chiaroscuro with a grounded, tactile look, deep charcoal stone, tobacco browns, subdued burnt ochre, a little wood-and-iron detail, matte surfaces. Wide landscape designed to crop to a 7:1 strip, keep the visual focus in the middle vertical third. The entire left 55% fades naturally to nearly black, calm negative space where pale live WPF text will be rendered. Keep highlights dim and avoid an evenly lit scene. No characters, no recognizable branded artwork, no logos, no game interface, no lettering, no frames or UI elements.

### 配装工作台图稿
[石窟锻炉](../D4Companion/Images/Menu/forge-workbench.jpg)使用内置 ImageGen 生成。画面以锻铁工具、石拱和局部余烬为主体，左侧留暗给实时界面文字。应用资源裁切成标题横幅。

### 应用图标与系统托盘徽记
[app.ico](../D4Companion/Images/app.ico)、[tray.ico](../D4Companion/Images/tray.ico) 与游戏内浮层入口图 [icon_diablo.png](../D4Companion/Images/Menu/icon_diablo.png) 使用内置 ImageGen 原创生成，并打包为 7 档多分辨率（`16/24/32/48/64/128/256 px`）透明通道 Windows 图标。主体采用黑曜锻铁哥特菱形盾、倒角暗金边框与中央切面血红灵魂石，在浅色与深色 Windows 11 任务栏下均保持高对比度与零黑边。
