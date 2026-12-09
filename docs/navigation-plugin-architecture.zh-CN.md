# 暗黑破坏神 IV 合规视觉导航模块（D4Companion.Navigation）调研与三工具协同重构方案

> 本文档面向大型子项目立项，系统回答以下四个核心问题：
> 1. 社区现有的《暗黑破坏神 IV》导航插件有哪些、能不能获取到、各自具备什么功能？
> 2. 它们采用什么技术栈编写、底层如何实现、合规与封号边界在哪里？
> 3. 如何组合 **REA**（`morluto/rea`）、**Craft Anything**（`storytold/craft-anything`）与 **REA Reconstruction Companion**（`ShadowSwaps/REA-Reconstruction-Companion`）三套工具完成 Clean-Room 架构取证与渐进式重构？
> 4. 如何将其深度融入当前 `Diablo4Companion` 仓库，落地一套 **100% 零内存触碰、零封号风险** 的纯视觉导航与地图浮层系统？

---

## 一、暗黑破坏神 IV 导航插件生态调研

《暗黑破坏神 IV》官方**没有**像《魔兽世界》那样提供官方插件 API，因此社区中被称为“导航插件”的工具实际分化为三大技术流派：

### 1. 代表项目与可获取性盘点

| 流派类别 | 代表项目 / 平台 | 可获取性 | 常用技术栈 | 账号风险 |
| --- | --- | --- | --- | --- |
| **A. 开源交互地图 & Overwolf 合规浮层** | [`lmachens/diablo4.th.gl`](https://github.com/lmachens/diablo4.th.gl)、[`regchiu/diablo4-map`](https://github.com/regchiu/diablo4-map)、[`shalzuth/SanctuaryMaps`](https://github.com/shalzuth/SanctuaryMaps)、暗黑核（D2Core）互动地图 | **完全开源 / 公开可获取** | TypeScript + React + Leaflet/Canvas + Overwolf / Electron | **零风险（推荐参考基准）** |
| **B. 纯视觉截屏 / OCR / 特征配准辅助** | `Diablo4Companion`（本仓库）、像素/小地图视觉识别类开源脚本 | **完全开源** | C# (.NET WPF) / Python + Emgu.CV (OpenCV) + Tesseract / DXGI 截屏 | **零风险（本项目目标路线）** |
| **C. 底层内存读取 HUD（含无障碍音频导航）** | `TurboHUD4 (THUD4)` / `D4HUD` / `LightningMOD`（闭源收费或小众分发）、[`Ali-Bueno/d4-assist`](https://github.com/Ali-Bueno/d4-assist)（开源视障无障碍辅助） | 无障碍工具开源；商业 HUD 多为闭源加壳 | C++ / C# + DirectX 11/12 (DXGI) 或 Direct2D Overlay + `ReadProcessMemory` | **高风险（违反暴雪 EULA，存在封号风险）** |

### 2. 导航插件的核心功能矩阵拆解

综合社区玩家对“导航插件”的实际使用场景，其能力可拆解为两层：**合规可实现层**与**仅内存读取层**。

| 功能模块 | 具体体验 | 纯视觉 + 离线地图能否实现？ | 说明 |
| --- | --- | --- | --- |
| **透明置顶大地图浮层** | 游戏内热键唤出半透明圣休亚瑞地图，支持点击穿透与 `Alt+滚轮` 缩放 | **完全可以（100%）** | 无需切出游戏，直接复用透明穿透窗 + 瓦片地图 |
| **固定点位与路线标注** | 莉莉丝祭坛、传送点、首领巢穴入口、要塞、地窖、支线任务点、地狱狂潮神秘宝箱可能刷新点 | **完全可以（100%）** | 结构化 JSON 坐标库 + 图层过滤 |
| **玩家当前位置同步** | 跑图时地图自动居中并跟随玩家位置与朝向 | **可以（纯视觉配准 85%+ 场景）** | 右上角小地图 ROI 截屏 + 区域名 OCR 粗定位 + OpenCV 特征匹配精定位 |
| **刷装目标联动导航** | 点击「刷装迷你浮层」里的首领（如格里戈利），地图自动定位到忏悔大厅并高亮最近传送点 | **完全可以（100%）** | 与本仓库 `BossLootTables.json` 和 `FarmingOverlayWindow` 原生打通 |
| **世界事件区域高亮** | 地狱狂潮区域、世界首领与军团倒计时叠加显示 | **完全可以（100%）** | 直接复用 Phase 3 已落地的 `WorldEventSchedule` |
| **地下城常见结构参考** | 进入噩梦地下城后展示该地下城的地图原型、常见分支规律与机关说明 | **可以（静态图鉴参考）** | 通过 OCR 识别地下城名切换参考图 |
| **地下城实时迷雾透视 / 视野外精英与地精雷达** | 未探索区域直接显示墙后怪物、祭坛、任务目标实时坐标 | **不可（严禁实现）** | 强依赖读取游戏进程内存实体列表，属于违规 MapHack |
| **自动寻路 / 自动按键施法** | 自动控制角色跑图、自动喝药连招 | **不可（严禁实现）** | 属于自动化外挂（Botting），直接触犯暴雪反作弊红线 |

### 3. 它们是用什么写的、底层怎么做的？

1. **窗口叠加层（Overlay 渲染）**：
   - **Web / Overwolf 路线**：用 TypeScript + React + Leaflet 渲染切片地图，托管在无边框透明窗口中，通过操作系统鼠标穿透属性（Electron 的 `setIgnoreMouseEvents(true)` 或 Win32 `WS_EX_TRANSPARENT | WS_EX_LAYERED`）让游戏操作不受遮挡。
   - **原生桌面路线**：用 C# (WPF / Direct2D / SkiaSharp) 或 C++ (DirectX 11/12 / ImGui) 创建置顶透明外挂窗口（注意：外置置顶透明窗比劫持游戏 DXGI SwapChain 更安全，不向游戏进程注入 DLL）。
2. **地图数据与坐标系**：
   - 使用金字塔瓦片（Zoom Level 0–N 的 PNG/WebP 切片）配合统一的世界坐标系 `(worldX, worldY) ↔ (tileX, tileY, pixelOffset)`，点位（POI）以 JSON 挂载到图层上。
3. **位置追踪机制的根本分水岭**：
   - **违规路线**：通过 `OpenProcess` + `ReadProcessMemory` 扫描游戏内存偏移（Offsets）读取角色坐标与实体表——每次游戏小更新偏移都会失效，且易被暴雪 Warden 检测。
   - **合规视觉路线（本项目采用）**：截取屏幕右上角小地图固定 ROI + 区域标题 OCR，利用 OpenCV（Emgu.CV）将小地图实时画面与底图瓦片做局部特征匹配（ORB/AKAZE/相位相关）+ 光流平滑，推算当前位置，全程**零内存读取、零进程注入**。

---

## 二、安全与合规红线（立项硬约束）

本仓库 `D4Companion.Navigation` 子项目必须严格遵守以下红线，任何阶段不得突破：

1. **绝不读取或写入游戏进程内存**（禁止 `OpenProcess`、`ReadProcessMemory`、驱动级读取）。
2. **绝不向游戏客户端注入 DLL 或 Hook DirectX/Vulkan 图形接口**（所有浮层一律采用独立的 Windows 外置透明置顶窗）。
3. **绝不实现自动寻路、自动移动或模拟游戏输入按键**。
4. **逆向与取证仅限合规参考对象**：REA 与 Craft Anything 的分析对象严格限定于**开源地图前端（如 `diablo4.th.gl`、`diablo4-map`）、公开瓦片/POI 格式规范、及桌面透明穿透浮层交互原型**，不得用于逆向暴雪游戏客户端反作弊机制或提取闭源内存偏移。

---

## 三、三工具协同 Clean-Room 重构工作流

你提到的三个项目分工高度互补，非常适合用来把“参考生态调研 → 规格抽取 → 分阶段落地 → 证据门禁验收”跑成标准化大工程流水线：

```mermaid
flowchart LR
    Ref["合规参考生态\n(开源交互地图 / Overlay 交互原型)"] --> REA["1. REA (morluto/rea)\n本机: /home/ns/workspace/rea\n静态/运行时取证 & Evidence 建档"]
    Ref --> CA["2. Craft Anything\n(storytold/craft-anything)\n~320 探针提取 DOM/Tokens/状态机"]
    REA -->|"Evidence Bundle + 契约边界"| Comp["3. REA Reconstruction Companion\n(ShadowSwaps)\n架构拆解 / 分阶段路线 / 验收标准"]
    CA -->|"Clean-Room 规格 + 渲染管线模型"| Comp
    Comp -->|"Phase A~E 工程任务书"| Impl["4. Diablo4Companion 工程实现\nD4Companion.Navigation (C#/.NET 10)"]
    Impl -->|"构建产物 + 回放观测日志"| Gate["5. REA 覆盖率与重构门禁\nevaluate_reconstruction_coverage"]
    Gate -->|"residual_unknowns 归零"| Release["交付发布\nWindows x64 实机验收"]
    Gate -->|"存在未决项 / 证据不足"| Comp
```

### 各工具精准职责与落地方案

#### 1. `REA`（`morluto/rea`，本机已位于 `/home/ns/workspace/rea`）
- **定位**：证据采集引擎 + 重构覆盖率审计门禁。
- **在本项目中的具体用法**：
  - 使用 REA MCP 工具对开源地图参考项目（如 `diablo4.th.gl` 瓦片加载逻辑、坐标投影算法、图层筛选契约）和目标 Windows 穿透浮层行为进行结构化取证，产出带摘要校验的 Evidence Bundle。
  - 利用本机已有能力 [reconstruction-coverage.md](file:///home/ns/workspace/rea/docs/reconstruction-coverage.md) 中的 `evaluate_reconstruction_coverage` 与 `verify_reconstruction`：
    - 为每个子模块声明 `boundary_id` 与 `required_surface_ids`（例如 `tile-projection`、`click-through-overlay`、`minimap-matcher`、`poi-boss-bridge`）；
    - 区分 `shipped-artifact`（打包产物校验）、`controlled-replay`（离线截图回放测试）、`live-observation`（Windows 实机窗口观测）三类证据等级；
    - 强制把所有 `residual_unknown_ids`（如不同分辨率/HDR 下小地图裁剪偏移）闭环清零后才允许里程碑过门禁。

#### 2. `Craft Anything`（`storytold/craft-anything`）
- **定位**：纯 Rust 高速探针引擎（~320 探针），负责从参考应用中提炼 Clean-Room 规格。
- **在本项目中的具体用法**：
  - 对开源 Web 地图与桌面浮层原型运行探针分析，自动抽取：
    - 地图控件的交互状态机（平移、缩放、图层勾选、搜索定位、收藏标记）；
    - 视觉层级与热键手势规范（浮层透明度分级、迷你模式 vs 展开大地图模式切换）；
    - 瓦片缓存与懒加载数据流模型。
  - **关键价值**：输出的是**语义级规格与干净架构模型**，而非复制原项目代码，天然满足 Clean-Room 重构要求，并能无缝套入本仓库 [ui-design.zh-CN.md](file:///home/ns/workspace/Diablo4/docs/ui-design.zh-CN.md) 的「暗黑 4 × 战网」Design Tokens。

#### 3. `REA Reconstruction Companion`（`ShadowSwaps/REA-Reconstruction-Companion`）
- **定位**：连接「逆向取证」与「工程重建」的 Agent 编排技能与规划中枢。
- **在本项目中的具体用法**：
  - 接收 REA 证据链 + Craft Anything 规格模型，输出：
    1. **模块契约清单（Surface Contracts）**：明确每个模块的输入、输出、性能预算（帧率/CPU/延迟）与依赖拓扑；
    2. **分阶段实施计划（Phase A–E）**：自动拆分为独立可测试的 PR/里程碑，避免大项目一次性失控；
    3. **回归验证脚本与验收表**：自动对齐 REA 的 `controlled-replay` 与 `live-observation` 证据格式，形成“开发 → 回放测试 → 覆盖审计 → 修复缺口”闭环。

---

## 四、`D4Companion.Navigation` 目标系统架构设计

新模块以独立类库 + 视图集成进现有解决方案（`D4Companion.sln`），最大化复用本仓库已完成的基础设施：

```mermaid
flowchart TB
    subgraph Existing["Diablo4Companion 现有基础设施（直接复用）"]
        Cap["ScreenCaptureHandler\n自适应截屏 (50ms~300ms)"]
        Ocr["OcrHandler\n简中 OCR + 置信度分级"]
        Loot["BossLootTables.json\n首领位置与门票"]
        Evt["WorldEventSchedule\n地狱狂潮/世界首领/军团计时"]
        UI["JournalPalette & Styles\n暗黑 4 × 战网设计体系"]
    end

    subgraph Nav["新增：D4Companion.Navigation 视觉导航子系统"]
        ROI["1. MinimapRoiExtractor\n右上角小地图 + 区域名裁剪"]
        Match["2. VisualLocationEngine\nOCR 粗定位 + OpenCV 局部特征配准 + 平滑滤波"]
        Store["3. MapDataStore\n本地瓦片缓存 + POI/首领/宝箱 JSON 库"]
        Route["4. RouteAndTargetPlanner\n最近传送点计算 + 刷装目标联动"]
        Render["5. NavigationOverlayWindow\n外置透明穿透浮层 (WS_EX_TRANSPARENT)"]
        Dock["6. NavigationView\n主窗口「圣休亚瑞地图」管理页"]
    end

    Cap --> ROI
    Ocr --> Match
    ROI --> Match
    Store --> Match
    Store --> Route
    Loot --> Route
    Evt --> Render
    Match --> Render
    Route --> Render
    UI --> Render
    UI --> Dock
    Store --> Dock
```

### 核心模块设计要点

#### 1. `MapDataStore`（瓦片与点位数据层）
- **瓦片方案对比**：
  - *选项 1（推荐 MVP）*：在主窗口「地图管理页」与浮层复用已集成的 **Edge WebView2 + 本地 Leaflet 瓦片服务**（零额外图形库、平滑缩放/聚合标记成熟、与 `BuildsHubView` 共享 WebView2 运行时）。
  - *选项 2（极致轻量游戏浮层）*：针对游戏内常驻透明小窗，采用 **WPF Canvas / SkiaSharp 原生离屏瓦片绘制**（无浏览器子进程常驻内存、点击穿透和透明底色 100% 稳定、严格遵循 `ui-design.zh-CN.md` 静止浮层零闪烁红线）。
  - **推荐组合**：主窗口「地图管理页」用 WebView2 + Leaflet 做完整大地图编辑与查点；游戏内透明穿透浮层用 **原生 SkiaSharp/WPF 瓦片渲染** 保证低延迟与极低内存占用。
- **POI 坐标库（`Data/SanctuaryPois.json`）**：
  - 字段：`id`、`category`（`waypoint` / `boss_lair` / `altar` / `helltide_chest` / `dungeon` / `stronghold`）、`zoneId`、`nameZh`、`nameEn`、`x`、`y`、`linkedBossId`（直接关联 `BossLootTables.json`）。

#### 2. `VisualLocationEngine`（纯视觉小地图定位引擎）
完全不碰内存，采用**两级视觉定位架构**解决大地图搜索空间过大的问题：
1. **第一级：区域名 OCR 粗定位（低频 1–2 Hz）**
   - 复用 `OcrHandler` 识别小地图上方/下方的区域名称（例如「干燥平原」「凯基斯坦」「哈维泽」），将候选搜索范围瞬间缩小 85% 以上。
2. **第二级：小地图局部视觉配准（中频 4–8 Hz，静止时自动退避至 1 Hz）**
   - 从 `ScreenCaptureHandler` 复用帧缓存截取右上角小地图 ROI（去除圆形遮罩外像素与玩家中心箭头干扰）；
   - 通过灰度归一化 + 边缘/道路掩码提取，使用 Emgu.CV 的 **ORB 特征点 + 局部窗口模板匹配（在上一帧预测位置周围小窗口搜索）** 计算 `(worldX, worldY)`；
   - 通过 **指数移动平均 / 简化卡尔曼滤波** 消除帧间抖动；若匹配得分低于置信度阈值则保持上一次有效坐标并显示“定位校准中”，绝不乱跳。
- **性能红线**：独立后台线程执行，与现有词缀 OCR 共享自适应降频策略，目标后台 CPU 增量 ≤ 3%、对游戏帧时间影响 < 0.5 ms。

#### 3. `NavigationOverlayWindow`（外置透明点击穿透浮层）
- **双模式热键切换**（接入现有 `NHotkey.Wpf` 快捷键录制体系）：
  - **穿透跟随模式（默认）**：设置 Win32 `GWL_EXSTYLE |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE`，鼠标点击 100% 穿透至游戏，不抢焦点。
  - **交互操作模式（按热键临时切入）**：取消 `WS_EX_TRANSPARENT`，支持拖拽调整浮层位置、滚轮缩放、点击切换图层（首领 / 传送点 / 祭坛 / 狂潮宝箱），按 `Esc` 或再次按热键立刻恢复穿透。
- **防误操作与静止原则**：严格遵守 [ui-design.zh-CN.md](file:///home/ns/workspace/Diablo4/docs/ui-design.zh-CN.md#L165)「游戏旁浮层静止原则」，禁循环粒子、禁 `BlurEffect`、禁每帧全图重绘（仅在坐标位移超过 2px 时局部更新变换矩阵）。

#### 4. 与 `Diablo4Companion` 现有核心能力的独家联动（差异化杀手锏）
这是单独的网页地图做不到、但我们可以做到的核心闭环：
- **刷装迷你浮层 → 一键导航**：在 `FarmingOverlayWindow` 点一下「格里戈利 · 干燥平原 · 忏悔大厅」，导航浮层自动高亮忏悔大厅坐标与最近传送点；
- **世界事件计时器 → 狂潮宝箱提示**：地狱狂潮开启期间，导航浮层自动点亮当前狂潮区的神秘折磨宝箱候选刷新点；
- **噩梦徽记识别 → 地下城位置定位**：当词缀 OCR 识别到背包里的梦魇地下城徽记时，可一键在地图上标出该地下城坐标与最近传送点。

---

## 五、分阶段实施路线图（Phase A → Phase E）

由于这是一个横跨视觉算法、地图渲染与桌面浮层的大项目，建议按 **REA Reconstruction Companion** 的分阶段门禁模式推进：

| 阶段 | 里程碑目标 | 关键交付物 | REA 门禁证据要求 | 预估工作量 |
| --- | --- | --- | --- | --- |
| **Phase A：环境与合规取证建档** | 打通 REA（本机已有）+ Craft Anything + REA Reconstruction Companion 三件套，完成合规参考分析 | 开源参考地图的 Evidence Bundle、POI 数据模式定义、`D4Companion.Navigation` 边界契约 `coverage.json` | `shipped-artifact`（参考协议/坐标投影公式验证无 `residual_unknowns`） | 3–5 天 |
| **Phase B：地图引擎 + 透明穿透浮层 MVP** | 落地主窗口「圣休亚瑞地图」页 + 游戏外置透明穿透浮层（热键开关、穿透/交互切换、缩放、透明度、首领巢穴与刷装清单联动） | `MapDataStore`、`NavigationOverlayWindow`、`NavigationView`、`SanctuaryPois.json`（含全巢穴首领/传送点/祭坛） | `live-observation`（Windows 默认/最小尺寸与点击穿透实机验证 + 0 报错日志） | 1–2 周 |
| **Phase C：纯视觉小地图定位引擎** | 实现区域名 OCR 粗定位 + Emgu.CV 小地图特征/模板配准 + 平滑防抖 + 静止降频 | `MinimapRoiExtractor`、`VisualLocationEngine`、多分辨率（1080p/1440p/4K）标定预设 | `controlled-replay`（离线游戏录屏/截图序列回放评测：定位命中率、偏移像素 P50/P95、单帧耗时） | 2–3 周 |
| **Phase D：刷装/狂潮/地下城全链路联动** | 打通「刷装迷你浮层一键标点」「地狱狂潮神秘宝箱图层」「梦魇地下城参考图鉴与路线提示」 | 联动消息协议、地下城图鉴索引、自定义路线书签 | `controlled-replay` + `live-observation` | 1–2 周 |
| **Phase E：实机性能压测与 REA 闭环发布** | 前台游戏实机对比开关浮层的 CPU/帧时间；全套覆盖审计通过后打包发布 | 实机性能报告（写入 `ui-design.zh-CN.md`）、`rea evaluate-reconstruction-coverage` 全绿报告 | `live-observation` + `package-proof` | 3–5 天 |

---

## 六、关键风险与工程对策

1. **不同分辨率 / 带鱼屏 / HDR 下小地图视觉差异**：
   - *对策*：复用现有 `SystemPresets` 思路按分辨率配置小地图 ROI 比例，预处理阶段做亮度/对比度归一化（CLAHE）抵抗 HDR 过曝；建立离线国服截图回归集持续校验。
2. **地图瓦片体积与版权边界**：
   - *对策*：不在主程序安装包里塞入数百 MB 的原始高分切片；采用「低清基础底图 + 按需缓存开源社区合规瓦片源（本地 `Config/MapTileCache`）」策略，既控包体积又清晰隔离数据源。
3. **小地图被任务提示/技能特效遮挡导致误匹配**：
   - *对策*：采用「运动连续性门限（单帧最大合理位移约束）+ 置信度门限」，遮挡帧自动丢弃并保持平滑惯性，避免图标瞬移闪烁。
4. **全屏独占模式无法叠加 WPF 浮层**：
   - *对策*：提示玩家使用《暗黑破坏神 IV》默认的「无边框窗口（Windowed Fullscreen）」模式（这也是游戏内本就默认且 `D4Companion` 现有词缀浮层依赖的模式）。

---

## 七、启动前准备清单（本机落地下一步）

1. **REA**：本机已就位在 `/home/ns/workspace/rea`（已包含 `evaluate_reconstruction_coverage` 与 `verify_reconstruction` 门禁能力）。
2. **Craft Anything**：按需克隆 `storytold/craft-anything`（Rust 环境）用于对开源参考地图执行探针分析。
3. **REA Reconstruction Companion**：接入 `ShadowSwaps/REA-Reconstruction-Companion` 技能包，将本文档的 Phase A–E 转为正式 `coverage.json` 边界声明与 Evidence 工作区。
4. **立项决策点**：在进入 Phase A 前，优先确认 **先做 Phase B（零视觉风险的静态穿透地图 + 首领/狂潮/传送点联动）** 还是 **同步录制 1080p/1440p 国服小地图样本为 Phase C 视觉定位铺路**。

---

## 八、补充评估：开源内存项目的安全拆解边界 & 「离线角色快照」替代存档方案

### 1. 用 REA 拆解开源参考项目 + 用 OCR 替换高风险采集层（可行性矩阵）

对于开源社区项目（例如视障无障碍辅助 `Ali-Bueno/d4-assist` 或交互地图前端 `diablo4.th.gl`），完全可以通过 **REA + Craft Anything + REA Reconstruction Companion** 做 Clean-Room 架构拆解——**保留安全的上层体验设计，用 OCR/纯视觉彻底替换掉读内存数据采集层**：

| 能力类别 | 上层功能是否可保留？ | 能否用 OCR / 纯视觉替代采集？ | 结论 |
| --- | --- | --- | --- |
| **语音/音效提示与事件播报** | 可以（完全安全） | 可以（触发源改为世界事件计时器 + OCR 识别太古/神话） | ✅ 建议纳入 |
| **刷图统计（耗时/掉落计数/效率）** | 可以（完全安全） | 可以（由 OCR 提示框事件流驱动） | ✅ 建议纳入 |
| **大世界地图浮层 + 首领/祭坛/狂潮宝箱标注** | 可以（完全安全） | 可以（小地图 ROI 配准 + 区域名 OCR 定位） | ✅ 阶段 5 核心 |
| **未探索迷雾后墙后怪 / 随机地下城出口透视** | — | **物理上不可替代**（屏幕未渲染像素无法视觉还原） | ❌ 永久排除 |

### 2. 为什么“读内存”没有绝对安全方案？

对于《暗黑破坏神 IV》这类强联网、接入暴雪 Warden 反作弊的游戏，**不存在“绝对安全”的进程内存读取方案**：
- 即使是“只读不写”（`OpenProcess` + `ReadProcessMemory`）或驱动/硬件级读取，均明确违反暴雪 EULA，且可能因句柄检测、特征扫描或延迟波次封号（Ban Wave）导致账号风险；
- 每次游戏热修都会改变内存结构偏移，维护成本极高。
- 因此本仓库坚持 **100% 零内存触碰、零 DLL 注入** 的底线。

### 3. 为什么无法“读本地存档”，以及更优的合法替代方案：「5 秒角色装备快照」

- **关键事实**：《暗黑破坏神 IV》采用**全服务器端权威存档（Server-Authoritative）**，玩家的角色属性、全身装备、背包与仓库全部保存在暴雪服务器，**本地硬盘不存在类似暗黑 2 `.d2s` 的角色存档文件**（本地仅保存画面/键位配置 `LocalPrefs.txt` 与客户端资源包）。
- **100% 合法且同样能实现「离线看装备 + 推荐提升方向」的替代方案**：
  1. **5 秒一键角色装备快照（`CharacterSnapshot`）**：在游戏内按 `C` 打开角色面板，鼠标依次悬停身上 10–12 件装备（每件 ~0.3 秒），复用本仓库现有 `OcrHandler` 自动采集并落盘为本地 `Config/CharacterSnapshot.json`（含部位、装等、暗金/威能、太古星标与全量词缀）；
  2. **离线配装诊断与提升优先级引擎**：随时离线对比目标 BD 预设，自动输出：
     - **缺件清单**：还缺哪件核心暗金 → 直接关联 `BossLootTables.json` 给出首领入口与门票；
     - **短板装备排序**：按有效词缀命中率（如 `1/3`、`2/3`）把身上最弱的 2–3 件装备排到最前，推荐优先去秘术师洗哪条词缀（直接联动 `EnchantPoolWindow` 给出洗出概率），或用低语古币优先赌哪个部位。

