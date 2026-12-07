# Diablo4Companion 界面设计规范

此规范适用于新的窗口、页面和浮层，以及现有界面的改版。首个实现是刷装手册，包含配装缺件清单和掉落速查。

## 从《暗黑破坏神 IV》提炼的原则

- **以实机菜单和设置页为配色依据。** 暗底略带冷色，控件比内容底色亮一层，骨白负责主要文字，暗红落在当前页签。实机设置截图的暗底常见像素约为 `#0A0B0D`，输入框约为 `#1E2223`。桌面版抬高底色亮度，保留两者之间的冷灰层次。 [实机设置截图](https://www.gameaccessibilitynexus.com/blog/2025/06/25/diablo-iv-anniversary-interview-with-drew-mccrory/) · [实机暂停菜单](https://caniplaythat.com/2023/07/18/diablo-iv-accessibility-review/)
- **操作和装备信息优先。** 用固定位置和稳定对齐让玩家扫到物品、部位、来源、状态。类别或稀有度通过文字加局部强调色表达，完成状态用勾号和文字反馈。 [暴雪界面与输入设计说明](https://news.blizzard.com/en-us/article/23308274/diablo-iv-quarterly-updatefebruary-2020)
- **使用原创装饰。** 可以采用原创中世纪拱廊、锻铁、旧纸和烛光。游戏界面截图、UI 框架、徽记和标识仅作研究参考。应用内图稿统一作为自身资源管理。

职业组对照实机职业营地和装备栏。营地里职业首先靠轮廓区别，装备栏把亮色留在选中格、短铭牌和装备字色。职业筛选排在搜索下方，采用一行紧凑的图标、名称和选中勾。窄窗口按原顺序换行。 [实机职业选择画面](https://caniplaythat.com/2023/07/18/diablo-iv-accessibility-review/) · [实机装备栏画面](https://www.pcgamer.com/games/rpg/diablo-4s-new-chaos-armor-is-a-card-game-inspired-response-to-criticisms-over-boring-seasonal-powers/) · [Frontend Design 技能](https://github.com/anthropics/skills/tree/main/skills/frontend-design)

配装工具参考 D4Builds 的固定装备槽、图标配文字的分类导航，以及 Mobalytics 的装备与词缀分区。词缀页的职业按钮、类别页签和搜索各占自己的层级。配置入口直接写「选择追踪项」，位置跨类别保持一致。 [D4Builds 配装规划器](https://d4builds.gg/build-planner/) · [Mobalytics 配装规划器](https://mobalytics.gg/diablo-4/planner/builds)

暗黑核的配装列表用技能图案帮助玩家扫读流派，装备详情把普通词条、先祖词条、回火和威能的标记排在各行左侧。普通词缀采用紧凑行，属性图标贴着文字，职业和编辑入口靠右。长效果仍使用可扫读的卡片，状态色只用于标记本身。 [暗黑核配装与词条截图](https://www.vgover.com/news/152686) · [配装操作说明](https://news.17173.com/content/11272024/205410314.shtml)

## 视觉与布局

| 角色 | 默认基准 | 用法 |
| --- | --- | --- |
| 窗口底色 | `#25292E` | 冷炭灰，供页面底面和弹窗 |
| 内容表面 | `#2F343A` | 炭灰上层，供列表、详情和输入区域 |
| 边线 | `#596067` | 冷铁灰，用于行分隔和控件边缘 |
| 主要文字 | `#EFE9DE` | 骨白，用于标题和物品名 |
| 次要文字 | `#C9C5BD` | 部位、类别和辅助信息 |
| 旧铜色 | `#C8AC7C` | 属性、装备部位和来源图标 |
| 选中底色 | `#434951` | 通用控件的低饱和状态色 |
| 当前页签 | `#573235` | 局部暗红，用于主导航与设置当前页签 |
| 警告文字 | `#ECA99C` | 保存失败、词缀重复和其他需要处理的状态 |

- 刷装手册采用目标列表和物品档案并排的布局。列表负责选目标和快速勾选，档案负责掉落来源、效果和查阅入口。两栏各自滚动，默认和最小尺寸都能找到主操作。装备名和来源可换行，列表行只保留识别所需的信息。
- 标题可有少量电影感，简中正文和控件使用系统可读字体。插画放在标题或档案上缘的独立区域，覆盖渐变保证文字对比。主要文字与背景对比度至少 4.5:1。
- 词条图标由游戏数据决定。普通词缀按稳定属性 ID 区分暴击、攻速、冷却、生命等含义，威能按游戏类别，暗金按装备部位，符印和符文按各自类型。候选项与已追踪项沿用同一映射，普通词缀遇到暂无匹配的 ID 时使用中性菱形。回火等状态使用独立标记，图标旁始终有文字。日后有可用的单项图稿时，按对应游戏 ID 登记。
- 同类功能沿用 [JournalControls.xaml](../D4Companion/Styles/JournalControls.xaml) 的按钮、图标、标签和焦点样式。主要操作用填充按钮，次要操作用描边。控件有悬停、按下、焦点和禁用反馈，图标配可见名称或可访问标签。

## 交互与动效

- 主导航用始终可见的横向类别，选中项只强调本页。刷装入口留在导航右侧，低频外部入口收进应用菜单。设置页以类别组织，名称在左、控件在右，右栏随鼠标悬停或键盘焦点提供解释。预设类别的右栏显示当前社区预设的参数与语言覆盖。 [D4 暂停菜单](https://caniplaythat.com/2023/07/18/diablo-iv-accessibility-review/) · [D4 实机设置页](https://www.gameaccessibilitynexus.com/blog/2025/06/25/diablo-iv-anniversary-interview-with-drew-mccrory/)
- 先让玩家选配装或搜索物品，再显示可执行的下一步。清单用「全部」「待获得」「已获得」浏览，勾选可逆。缺少核对出处时给出明确状态。由清单打开掉落后，提供返回入口，并定位回原目标。
- 鼠标和键盘都可完成核心任务。Tab 到达筛选、勾选、来源和返回，Space 操作选项，Enter 打开来源，Esc 关闭浮层。焦点可见，颜色之外还有文字或勾号反馈。
- 通用和八个职业使用各自的图标与本地化名称，作为独立的可多选按钮。职业组使用紧凑的图标按钮。选中状态包含文字和勾号，切换后保留焦点。全选只刷新一次列表和保存一次设置，其他分类筛选沿用同一组交互状态。
- 编辑词缀时，用窄边面板显示词条名称和属性图标。部位按钮同时显示高对比线稿和名称，已追踪部位显示具体词缀状态。重复项目在对应行和完成按钮旁给出提示。遮罩降低背景亮度，面板保持原不透明度。
- 页面和详情切换采用一次性短淡入，目标为约 130–180 毫秒。进度或勾选反馈约 100–180 毫秒。动画只改变不透明度、进度或局部变换，操作本身立即生效。遵循 Windows 动画设置，关闭系统动效时直接显示结果。
- 游戏旁浮层保持静止。禁止循环粒子、持续闪烁、实时模糊或靠动画刷新静态内容。大型图稿只裁切显示需要的区域，进度保存避免重写无关数据。

## 交付检查

1. 在 Windows 实际查看默认尺寸和最小尺寸，检查简中长物品名、空预设、无来源、键盘焦点和关闭动画后的操作。
2. 对改动涉及的操作记录数据量、样本数、中位数和第 95 百分位。优先覆盖开页、切预设、勾选保存以及速查跳转。说明测试包括的布局、磁盘和渲染范围。
3. 游戏性能用前台实机对比浮层开关，独立记录 CPU、游戏帧时间、截图与 OCR。界面响应数据只用于评价 Companion 窗口。

## 刷装手册图稿

[拱廊档案室](../D4Companion/Images/Menu/loot-journal-archive.png)使用内置 ImageGen 生成。生成提示词如下。

> Use case: stylized-concept. Create a wide original backdrop for the short masthead of a dark gothic fantasy desktop loot journal. A weathered medieval archive with a tall broken pointed stone arch and two very faint amber candle embers, concentrated only on the far right around the middle horizontal band. Old-master chiaroscuro with a grounded, tactile look, deep charcoal stone, tobacco browns, subdued burnt ochre, a little wood-and-iron detail, matte surfaces. Wide landscape designed to crop to a 7:1 strip, keep the visual focus in the middle vertical third. The entire left 55% fades naturally to nearly black, calm negative space where pale live WPF text will be rendered. Keep highlights dim and avoid an evenly lit scene. No characters, no recognizable branded artwork, no logos, no game interface, no lettering, no frames or UI elements.
