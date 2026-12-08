# Diablo4Companion 界面设计规范

此规范适用于新的窗口、页面和浮层，以及现有界面的改版。首个实现是刷装手册，包含配装缺件清单和掉落速查。

## 从《暗黑破坏神 IV》提炼的原则

- **从实机菜单与设置页提炼明暗层级。** 桌面界面采用暖黑画布、焦黑石板和锻铁边框。控件比画布亮一层，骨白用于主要文字，暗红标记当前页签，暗金标记焦点和重要操作。 [实机设置截图](https://www.gameaccessibilitynexus.com/blog/2025/06/25/diablo-iv-anniversary-interview-with-drew-mccrory/) · [实机暂停菜单](https://caniplaythat.com/2023/07/18/diablo-iv-accessibility-review/)
- **操作和装备信息优先。** 用固定位置和稳定对齐让玩家扫到物品、部位、来源、状态。类别或稀有度通过文字加局部强调色表达，完成状态用勾号和文字反馈。 [暴雪界面与输入设计说明](https://news.blizzard.com/en-us/article/23308274/diablo-iv-quarterly-updatefebruary-2020)
- **使用原创装饰。** 可以采用原创中世纪拱廊、锻铁、旧纸和烛光。游戏界面截图、UI 框架、徽记和标识仅作研究参考。应用内图稿统一作为自身资源管理。

职业组对照实机职业营地和装备栏。营地里职业首先靠轮廓区别，装备栏把亮色留在选中格、短铭牌和装备字色。职业筛选排在搜索下方，采用一行紧凑的图标、名称和选中勾。窄窗口按原顺序换行。 [实机职业选择画面](https://caniplaythat.com/2023/07/18/diablo-iv-accessibility-review/) · [实机装备栏画面](https://www.pcgamer.com/games/rpg/diablo-4s-new-chaos-armor-is-a-card-game-inspired-response-to-criticisms-over-boring-seasonal-powers/) · [Frontend Design 技能](https://github.com/anthropics/skills/tree/main/skills/frontend-design)

配装工具参考 D4Builds 的固定装备槽、图标配文字的分类导航，以及 Mobalytics 的装备与词缀分区。词缀页的职业按钮、类别页签和搜索各占自己的层级。「追踪设置」入口的位置跨类别保持一致。 [D4Builds 配装规划器](https://d4builds.gg/build-planner/) · [Mobalytics 配装规划器](https://mobalytics.gg/diablo-4/planner/builds)

暗黑核的配装列表用技能图案帮助玩家扫读流派，装备详情把普通词条、先祖词条、回火和威能的标记排在各行左侧。普通词缀采用紧凑行，属性图标贴着文字，职业和编辑入口靠右。长效果仍使用可扫读的卡片，状态色只用于标记本身。 [暗黑核配装与词条截图](https://www.vgover.com/news/152686) · [配装操作说明](https://news.17173.com/content/11272024/205410314.shtml)

## 视觉与布局

| 角色 | 默认基准 | 用法 |
| --- | --- | --- |
| 窗口底色 | `#0B0A09` / `#12100E` | 暖黑画布，用于窗口和导航底面 |
| 内容表面 | `#1A1715` | 焦黑石板，用于列表、详情和输入区域 |
| 边线 | `#3A332C` | 锻铁边框，浮层增加一条 18% 不透明度内描边 |
| 主要文字 | `#E6DEC8` | 骨白，用于标题和物品名 |
| 次要文字 | `#A89F91` | 部位、类别和辅助信息 |
| 暗金 | `#C29B57` | 属性、部位、来源图标和键盘焦点 |
| 选中底色 | `#362922` | 通用控件的低饱和状态色 |
| 当前页签 | `#3D0A0A` | 深血红底色与暗金指示线 |
| 高危按钮 | `#8B1E1E` / `#B52626` | 删除入口的默认与悬停底色 |
| 警告文字 | `#ECA99C` | 保存失败、词缀重复和其他需要处理的状态 |

- 配装工作台左栏常驻当前预设，预设管理可展开。装备槽按固定顺序排列，数字显示该部位的追踪条数，选中后下方展示可编辑的追踪项。右栏依次放置搜索、职业或类型筛选、类别页签和虚拟化词条列表。方向键浏览词条，Enter 或双击打开编辑。
- 刷装手册把预设、筛选和目标放在同一栏，把进度和物品档案放在另一栏。掉落速查在详情标题下优先显示来源，收藏、外部资料和返回入口与详情在一起。两栏各自滚动，装备名和来源可换行。
- 标题可有少量电影感，简中正文和控件使用系统可读字体。插画放在标题或档案上缘的独立区域，覆盖渐变保证文字对比。主要文字与背景对比度至少 4.5:1。
- 词条图标由游戏数据决定。普通词缀按稳定属性 ID 区分暴击、攻速、冷却、生命等含义，威能按游戏类别，暗金按装备部位，符印和符文按各自类型。候选项与已追踪项沿用同一映射，普通词缀遇到暂无匹配的 ID 时使用中性菱形。回火等状态使用独立标记，图标旁始终有文字。日后有可用的单项图稿时，按对应游戏 ID 登记。
- 从 [JournalPalette.xaml](../D4Companion/Styles/JournalPalette.xaml) 读取颜色，沿用 [JournalControls.xaml](../D4Companion/Styles/JournalControls.xaml) 的按钮、图标、标签和焦点样式。面板和控件的圆角控制在 0–2 DIP。主要操作使用深红内渐变与窄金边，次要操作使用深铁底色与细内描边。控件有悬停、按下、焦点和禁用反馈，图标配可见名称或可访问标签。

## 按钮与提示

暴雪的 UI 设计更新将降低背景饱和度、辅以边框提示和保持输入路径清晰列为装备栏原则。Companion 用相同的原则标记操作层级，并为动作提供可见名称或可读的提示。 [暴雪 UI 设计更新](https://news.blizzard.com/en-us/article/23308274/diablo-iv-quarterly-updatefebruary-2020) · [输入与阅读辅助](https://news.blizzard.com/en-us/article/23954932/combatting-demons-with-accessibility-in-diablo-iv)

| 控件 | 外观 | 用户可做什么 |
| --- | --- | --- |
| 主操作 | 深红渐变、暗金细边、骨白字 | 打开缺件清单或对应掉落、收藏目标、完成编辑 |
| 次操作 | 锻铁渐变、细内描边，悬停边线提亮 | 打开追踪设置、管理预设、返回清单 |
| 危险操作 | 血红底与细金边 | 删除预设，经确认后影响预设及其缺件进度 |
| 页签与装备槽 | 选中时深红底，页签用金线，装备槽带名称和计数 | 切换当前页面或部位，数字表示该部位的追踪条数 |
| 职业与状态筛选 | 方形窄边，名称与勾号共同表示选中 | 可多选职业，清单可按获得状态筛选 |
| 行操作 | 图标按钮配悬停提示和可访问名称 | 编辑词条、编辑提示色、移除当前行 |

在配装工作台中，装备浮层的提示说明当前预设如何影响游戏内匹配，追踪设置的提示说明会打开哪个范围的配置。装备与词条语言选择只作用于游戏数据名称，界面语言在设置中选择。方向键可浏览目录，Enter 或双击打开词条。紧凑尺寸优先保证结果仍可浏览。

词缀、威能、符印、暗金与符文的追踪设置把说明放在选项名称下，右侧放开关或有明确名称的操作。底部说明更改即时保存，可用「完成」或 Esc 关闭。符印模式显示「保留所选词缀」和「避开所选词缀」，沿用已有设置值。重置最低值时先说明影响范围，确认框默认聚焦「取消」。

## 交互与动效

- 主导航用始终可见的横向类别，选中项只强调本页。刷装入口和应用菜单放在窗口标题栏右侧，让导航独占一行。设置采用类别、选项、详情三栏。选项名称在左、控件在右，详情随鼠标悬停或键盘焦点更新。预设类别的右栏显示当前社区预设的参数与语言覆盖。 [D4 暂停菜单](https://caniplaythat.com/2023/07/18/diablo-iv-accessibility-review/) · [D4 实机设置页](https://www.gameaccessibilitynexus.com/blog/2025/06/25/diablo-iv-anniversary-interview-with-drew-mccrory/)
- 先让玩家选配装或搜索物品，再显示可执行的下一步。清单用「全部」「待获得」「已获得」浏览，勾选可逆。缺少核对出处时给出明确状态。由清单打开掉落后，提供返回入口，并定位回原目标。
- 鼠标和键盘都可完成核心任务。Tab 到达筛选、勾选、来源和返回，Space 操作选项，Enter 打开来源，Esc 关闭浮层。焦点可见，颜色之外还有文字或勾号反馈。
- 通用和八个职业使用各自的图标与本地化名称，作为独立的可多选按钮。职业组使用紧凑的图标按钮。选中状态包含文字和勾号，切换后保留焦点。全选只刷新一次列表和保存一次设置，其他分类筛选沿用同一组交互状态。
- 编辑词缀时，用窄边面板显示词条名称和属性图标。部位按钮同时显示高对比线稿和名称，已追踪部位显示具体词缀状态。重复项目在对应行和完成按钮旁给出提示。遮罩降低背景亮度，面板保持原不透明度。
- 页面与详情在切换时淡入 160 毫秒。对话框以 `cubic-bezier(0.16, 1, 0.3, 1)` 淡入并从下方 8 DIP 归位，时长 280 毫秒。退场以 `cubic-bezier(0.4, 0, 1, 1)` 淡出 180 毫秒。按钮扫光与页签指示线采用 `cubic-bezier(0.25, 0.1, 0.25, 1)`，时长 160–180 毫秒。进度条用局部缩放显示变化。只动画化不透明度和变换，内容和操作状态立即更新。关闭 Windows 动画时直接显示结果。
- 提示在鼠标停留 100 毫秒后出现。删除预设先显示预设名称和受影响的清单进度，并将键盘焦点放在取消。
- 游戏旁浮层保持静止。禁止循环粒子、持续闪烁、实时模糊或靠动画刷新静态内容。大型图稿只裁切显示需要的区域，进度保存避免重写无关数据。

## 交付检查

1. 在 Windows 实际查看默认尺寸和最小尺寸，检查简中长物品名、空预设、无来源、键盘焦点和关闭动画后的操作。
2. 对改动涉及的操作记录数据量、样本数、中位数和第 95 百分位。优先覆盖开页、切预设、勾选保存以及速查跳转。说明测试包括的布局、磁盘和渲染范围。
3. 游戏性能用前台实机对比浮层开关，独立记录 CPU、游戏帧时间、截图与 OCR。界面响应数据只用于评价 Companion 窗口。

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

## 刷装手册图稿

[拱廊档案室](../D4Companion/Images/Menu/loot-journal-archive.png)使用内置 ImageGen 生成。生成提示词如下。

> Use case: stylized-concept. Create a wide original backdrop for the short masthead of a dark gothic fantasy desktop loot journal. A weathered medieval archive with a tall broken pointed stone arch and two very faint amber candle embers, concentrated only on the far right around the middle horizontal band. Old-master chiaroscuro with a grounded, tactile look, deep charcoal stone, tobacco browns, subdued burnt ochre, a little wood-and-iron detail, matte surfaces. Wide landscape designed to crop to a 7:1 strip, keep the visual focus in the middle vertical third. The entire left 55% fades naturally to nearly black, calm negative space where pale live WPF text will be rendered. Keep highlights dim and avoid an evenly lit scene. No characters, no recognizable branded artwork, no logos, no game interface, no lettering, no frames or UI elements.


## 配装工作台图稿

[石窟锻炉](../D4Companion/Images/Menu/forge-workbench.jpg)使用内置 ImageGen 生成。画面以锻铁工具、石拱和局部余烬为主体，左侧留暗给实时界面文字。应用资源裁切成标题横幅。
