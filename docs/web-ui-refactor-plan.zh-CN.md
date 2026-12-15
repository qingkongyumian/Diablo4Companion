# Diablo4Companion C# 后端 + Web 前端（WebView2）重构架构设计与落地方案

> **文档状态**：方案评审版（2026-12-15）  
> **适用范围**：`D4Companion` 主桌面客户端重构（彻底替换 WPF XAML 主界面，全面升级为 `Vue 3 + TypeScript + Tailwind CSS` Web 前端，完整复用 `D4Companion.Services` C# 核心引擎与游戏内原生穿透浮层）

---

## 一、重构背景与核心目标

### 1.1 当前仓库代码体量与痛点诊断

截至提交 `52ce0ef6` 后，对当前仓库代码结构实测统计如下：

| 层级 | 模块 | 文件数 | 代码行数 | 现状评估 |
| --- | --- | ---: | ---: | --- |
| **后端核心业务与识别引擎** | [D4Companion.Services](file:///home/ns/workspace/Diablo4/D4Companion.Services) + [D4Companion.Entities](file:///home/ns/workspace/Diablo4/D4Companion.Entities) | 102 | ~22,577 | **高价值可复用**：DXGI/GDI 截屏、RapidOCRLite PP-OCRv6、切行与词缀匹配、暗黑核/外站 BD 导入、角色快照诊断、赛季指南全部已跑通 |
| **WPF 界面层** | [D4Companion/Views](file:///home/ns/workspace/Diablo4/D4Companion/Views) + `ViewModels` + `Styles` | 140 | ~32,628 | **核心痛点**：XAML 复杂排版、DPI/ClearType 字体渲染易糊/重叠、跨栏缩放受限、WebView2 空域遮挡（Airspace）、视觉打磨效率低 |
| **单元测试** | [D4Companion.Tests](file:///home/ns/workspace/Diablo4/D4Companion.Tests) | 25 | ~3,117 | 覆盖词缀识别、OCR、快照诊断、指南校验（110 条离线核心用例全绿） |

### 1.2 重构目标（4 个必须达成的工程指标）

1. **全面对标并超越暗黑核（D2Core）桌面体验**：用现代 Web 技术（HTML/CSS + Canvas 2D/SVG）重绘「我的构筑」「BD 大厅」「词缀过滤」「赛季指南」「刷图监控」「设置」全部主界面，消灭硬编码空框、重叠胶囊、固定窄格子巅峰盘等 WPF 历史顽疾。
2. **100% 复用已调通的 C# 底层能力**：保留 `RapidOcrLiteEngine`、`ScreenCaptureHandler`、`ScreenProcessHandler`、`OverlayHandler`、`AffixManager`、`BuildsManagerD2Core`、`CharacterSnapshotService` 等 29 个后端服务，零识别回归风险。
3. **主窗口全 Web，游戏内浮层保留原生低延迟**：主窗口去除 WPF 业务控件，只留极薄壳层承载全屏 WebView2；游戏内实时框选与跟点浮层（`OverlayHandler`、`FarmingOverlayWindow`、`ParagonOverlayWindow`）继续保持轻量原生 Win32 透明穿透窗口，不抢游戏焦点、不增加显卡合成负担。
4. **严格隔离通信层，未来可无缝迁往 Rust + Tauri v2**：前端所有原生能力统一经由单文件异步传输层（`src/api/transport.ts`）收发 JSON-RPC 2.0；若未来启动纯 Rust 版本，仅需替换该文件内的 ~40 行调用，前端代码 **95% 以上原封不动复用**。

---

## 二、GitHub 高 Star `C# + Web 前端` 最佳实践调研

结合 GitHub 上同类型高 Star 桌面伴侣项目与微软官方工程实践，提炼出本方案直接采纳的架构范式：

### 2.1 参考项目与官方范式拆解

| 参考对象 | 技术组合 | 值得本项目的关键实践 |
| --- | --- | --- |
| **`vrcx-team/VRCX`**（VRChat 桌面伴侣） | C# Windows 后端 + **Vue.js** 前端 + 原生托盘/游戏日志与进程监控 | 极其相似的“游戏伴侣”形态：系统级进程监控、热键、本地缓存、系统托盘留在 C#；复杂表单、多栏详情、高密度列表、悬浮卡片全部交给 Vue SPA。 |
| **`MicrosoftEdge/WebView2Samples`**（官方最佳实践） | WPF/WinForms + `CoreWebView2` | 1. 使用 `SetVirtualHostNameToFolderMapping` 虚拟域名托管前端静态包；<br>2. 使用异步 `PostWebMessageAsJson` + `WebMessageReceived` 做双向消息；<br>3. 单例 `CoreWebView2Environment` 共享进程树；<br>4. 生产环境收敛 DevTools 与 Origin 权限。 |
| **`tryphotino/photino.NET` & `NetDimension/NanUI`** | 轻量无边框窗口 + Web 前端（Vite HMR / 静态资源） | 开发期直连 Vite DevServer 实现毫秒级热更新（HMR）；发布期打包静态产物零外部 HTTP 端口；无边框窗口保留 Win11 原生圆角阴影与边缘拖拽调整尺寸。 |
| **`rocksdanister/lively`**（Lively Wallpaper） | WinUI / C# 后台调度 + WebView2 渲染隔离 | 将重度前端渲染与本地文件系统/原生窗口解耦，利用 `DefaultBackgroundColor` 与异步预热消除白屏闪烁。 |

### 2.2 本项目必须遵守的 6 条落地铁律

1. **严禁使用 `file:///` 加载前端**：`file:///` 会触发 CORS 拦截、破坏 ES Module 加载并导致 SPA 路由异常；必须使用 `SetVirtualHostNameToFolderMapping`（如 `https://app.d4c.local/`）。
2. **严禁使用 `AddHostObjectToScript` 暴露复杂 C# 对象**：同步 COM 代理容易导致 UI 死锁、序列化泄漏与跨线程异常；全部改用纯异步 **JSON-RPC 2.0（`PostWebMessageAsJson`）**。
3. **全局强制单例 `CoreWebView2Environment`**：所有 WebView2（主壳 + 偶发的外部网页浏览）必须复用同一 `UserDataFolder`（`Config/WebView2Cache`）与共享环境（沿用已新建的 [WebView2EnvironmentHelper.cs](file:///home/ns/workspace/Diablo4/D4Companion/Helpers/WebView2EnvironmentHelper.cs)），避免多套 Chromium 进程树吃光内存。
4. **本地图片/装备 3D 贴图/雕文图标走第二虚拟域名零拷贝读取**：将 `Config/Cache/` 映射到 `https://assets.d4c.local/`，网页侧直接写 `<img src="https://assets.d4c.local/D4Art/glyph/...">`，禁止将本地图片转 Base64 塞进 JSON 传输。
5. **开发期 Vite HMR，发布期静态托管**：开发时通过环境变量 `D4C_WEB_DEV_URL=http://localhost:5173` 让桌面壳秒连 Vite 热更新；发布构建时运行 `npm run build` 输出至 `WebUI/`，由 `D4Companion.csproj` 随包复制。
6. **严禁把游戏内实时透明标框浮层塞进 WebView2**：游戏内悬浮窗继续使用独立轻量原生 WPF/Win32 穿透窗体，主窗口 WebView2 通过事件监听后台同步状态即可。

---

## 三、总体架构设计

### 3.1 分层架构与通信拓扑

```mermaid
flowchart TD
    subgraph Frontend["web-ui 前端应用 (Vue 3 + TypeScript + Tailwind CSS)"]
        UI_Shell["无边框顶栏与左侧导航 (app-region: drag)"]
        UI_Studio["我的构筑工作台 (纸娃娃 / 技能树 / Canvas 多盘巅峰 / 9树战争计划)"]
        UI_Pages["BD大厅 / 词缀过滤 / S16赛季指南 / 刷图监控 / 设置"]
        RPC_Client["src/api/transport.ts (JSON-RPC 2.0 隔离层)"]
    end

    subgraph Bridge["D4Companion 桌面宿主与通信桥 (WPF WebShellWindow + WebBridge)"]
        Shell["WebShellWindow (WindowChrome 无边框 + Tray + DefaultBackgroundColor)"]
        VHost1["虚拟域名 https://app.d4c.local -> WebUI/"]
        VHost2["虚拟域名 https://assets.d4c.local -> Config/Cache/"]
        Router["WebRpcDispatcher (Method 路由 + 异常统一封装)"]
        EventPump["WebEventPublisher (WeakReferenceMessenger -> Push Event)"]
    end

    subgraph Core["现有 C# 核心引擎 (D4Companion.Services 100% 复用)"]
        Svc_Build["BuildsManagerD2Core / AffixManager / SeasonGuideService"]
        Svc_Snap["CharacterSnapshotService / CharacterUpgradeDiagnostics"]
        Svc_Ocr["ScreenCaptureHandler / ScreenProcessHandler / RapidOcrLiteEngine"]
        Svc_Overlay["OverlayHandler / FarmingOverlayWindow / ParagonOverlayWindow (游戏内原生穿透浮层)"]
    end

    UI_Shell --> RPC_Client
    UI_Studio --> RPC_Client
    UI_Pages --> RPC_Client

    RPC_Client <-->|"PostWebMessageAsJson / WebMessageReceived"| Router
    EventPump -->|"PostWebMessageAsJson (snapshot.updated / ocr.telemetry)"| RPC_Client

    VHost1 -->|"零延迟本地静态资源"| Frontend
    VHost2 -->|"零拷贝 3D 装备/雕文/暗黑核缓存图"| UI_Studio

    Router --> Svc_Build
    Router --> Svc_Snap
    Router --> Svc_Ocr
    Router --> Svc_Overlay
    Svc_Ocr --> Svc_Overlay
    Svc_Snap --> EventPump
    Svc_Ocr --> EventPump
```

### 3.2 请求与实时事件推送时序

```mermaid
sequenceDiagram
    participant Vue as "Vue 3 前端 (web-ui)"
    participant Transport as "transport.ts (RPC 客户端)"
    participant Host as "WebRpcDispatcher (C# UI 线程)"
    participant Svc as "D4Companion.Services (后台线程)"

    Vue->>Transport: invoke("presets.activate", { name })
    Transport->>Host: postMessage({ id, method: "presets.activate", params })
    Host->>Svc: Task.Run(() => 切换预设 + 重算诊断)
    Svc-->>Host: 返回 PresetDetail + DiagnosticReport
    Host-->>Transport: PostWebMessageAsJson({ id, result })
    Transport-->>Vue: Promise resolve，Pinia 状态秒级更新

    Note over Svc,Vue: 游戏内按热键录制装备（C# 主动推送）
    Svc->>Host: SnapshotChanged / OcrTelemetry 事件
    Host->>Vue: PostWebMessageAsJson({ event: "snapshot.slotUpdated", data })
    Vue->>Vue: 自动高亮纸娃娃对应部位与缺口变化
```

### 3.3 仓库目标目录结构

```text
Diablo4/
├── web-ui/                               # 新增：独立可构建、可脱离 C# 预览的现代前端工程
│   ├── package.json                      # Vue 3 + Vite + TypeScript + Tailwind CSS v4 + Pinia + Lucide
│   ├── vite.config.ts                    # build.outDir 支持输出到编译产物目录
│   ├── index.html
│   └── src/
│       ├── api/
│       │   ├── transport.ts              # 唯一耦合 WebView2 的文件（未来切 Tauri 只改此文件）
│       │   ├── types.ts                  # 与 C# DTO 严格对齐的 TypeScript 类型契约
│       │   └── endpoints.ts              # 强类型业务 API 封装
│       ├── stores/                       # Pinia 全局状态（当前构筑、快照诊断、系统设置、世界事件）
│       ├── layouts/
│       │   └── AppShell.vue              # 自定义暗黑风无边框顶栏、可折叠侧栏、世界事件条
│       ├── components/
│       │   ├── d4/                       # 暗黑4通用组件：装备浮卡、太古/回火/精造徽章、符文联结
│       │   └── paragon/                  # HTML5 Canvas 2D 多盘无缝拼接、缩放、节点路径渲染器
│       └── views/
│           ├── BuildStudio/              # 我的构筑（总览/技能/多盘巅峰/9树战争计划/攻略/词缀清单/实机抽屉）
│           ├── BuildsHub/                # BD 大厅（本地库 + 多源抓取 + 内置 WebView 浏览器）
│           ├── AffixWorkbench/           # 词缀与威能/暗金/徽记/符文过滤工作台（虚拟列表）
│           ├── SeasonGuide/              # S16 赛季指南
│           ├── TelemetryAndTrade/        # 刷图监控 / OCR 反馈样本 / 交易估值
│           └── Settings/                 # 系统设置 / 热键 / 分辨率与 OCR 参数
├── D4Companion/
│   ├── WebBridge/                        # 新增：极薄宿主壳层与 JSON-RPC 分发器
│   │   ├── WebShellWindow.xaml           # 无边框 WindowChrome + 单一全屏 WebView2
│   │   ├── WebShellWindow.xaml.cs
│   │   ├── WebRpcProtocol.cs             # Request / Response / Error / Event DTO
│   │   ├── WebRpcDispatcher.cs           # 反射或显式注册的异步方法路由
│   │   ├── WebEventPublisher.cs          # 订阅 Messenger 与 Service 事件向前端推送
│   │   └── Handlers/                     # 按模块拆分的 RPC Handler（Build/Snapshot/Ocr/Settings...）
│   └── ...                               # 原有游戏内浮层（OverlayHandler / FarmingOverlayWindow 等保留）
└── docs/
    └── web-ui-refactor-plan.zh-CN.md     # 本文档
```

---

## 四、详细技术设计方案

### 4.1 极薄外壳与无边框窗体（`WebShellWindow`）

WPF 宿主不再承载任何业务界面，仅负责**系统原生窗体行为（圆角、阴影、最大化、Aero Snap、边缘缩放、托盘图标）**与**托管单一 `WebView2`**：

1. **消除 WPF 与 WebView2 空域冲突（Airspace）**：
   - 使用 `WindowChrome`（`CaptionHeight="0"`, `ResizeBorderThickness="6"`, `CornerRadius="8"`, `UseAeroCaptionButtons="False"`）配合 `AllowsTransparency="False"` + `WindowStyle="None"`（或 Win11 `DWMWA_WINDOW_CORNER_PREFERENCE`），保证 Win11 原生边缘缩放、Aero Snap 与硬件加速合成不掉帧。
   - 整个窗口内部只放一个全屏填充的 `<wv2:WebView2>`（留出最大化时 `0px`、正常态 `1px` 边框），窗口控制按钮（最小化/最大化/关闭/导航折叠）全部由前端 HTML/CSS 在顶栏右上方渲染。
2. **原生级拖拽与缩放**：
   - 在 `CoreWebView2Settings` 中，**仅当导航目标 Host 为 `app.d4c.local`（或本地 Vite DevServer）时**启用 `IsNonClientRegionSupportEnabled = true`；前端顶栏直接声明 CSS `app-region: drag`，按钮与下拉框声明 `app-region: no-drag`，实现跟原生窗口一模一样的拖拽、双击最大化体验。
   - 同时保留 `app.windowControl` RPC（`minimize` / `toggleMaximize` / `close` / `startDrag`）作为所有环境兜底。
3. **启动零白屏与安全策略**：
   - 初始化时立即设置 `webView.DefaultBackgroundColor = Color.FromArgb(255, 11, 11, 14)`（与暗黑画布 `#0B0B0E` 完全一致）。
   - Release 模式关闭默认浏览器快捷键干扰（如禁用网页缩放误触与非受控弹窗）；`NewWindowRequested` 统一拦截外部链接（如百科、直播链接）用系统浏览器打开；**生产打包仍保留可控开关或仅在 `DebugMode` 启用 DevTools**。

### 4.2 双虚拟域名资源托管与本地缓存零拷贝

| 虚拟域名 | 映射物理路径 | 权限策略 | 用途说明 |
| --- | --- | --- | --- |
| `https://app.d4c.local` | `{AppBase}/WebUI` | `Allow` | 托管 Vue 3 编译后的 `index.html`、`assets/*.js`、`assets/*.css` |
| `https://assets.d4c.local` | `{AppBase}/Config/Cache` | `Allow` | 直接读取本地已缓存的 `D4Art/`（3D 装备、雕文、技能、战争计划图标）、`Paperdoll/`、`D4Catalog/` |
| `https://static.d4c.local` | `{AppBase}/Images` | `Allow` | 直接复用现有打包内的暗黑4原生底图与静态小图标（太古/回火/符文/威能等） |

- **路由模式**：前端采用 `createWebHashHistory()`（或 `MemoryHistory`），彻底免除虚拟域名刷新子路径 404 问题，打包后直接零配置运行。
- **开发期热更新**：`WebShellWindow` 启动时读取 `Environment.GetEnvironmentVariable("D4C_WEB_DEV_URL")`（例如 `http://localhost:5173`）；存在时直接导航到 Vite DevServer 并开放 DevTools，改一行 Vue/CSS **50ms 内界面实时刷新，无需重编 C#**。

### 4.3 强类型 JSON-RPC 2.0 协议与前端隔离层

#### 协议报文格式

```json
// 1. 前端 -> C# 请求
{ "id": 1024, "method": "builds.getStudioDetail", "params": { "presetName": "..." } }

// 2. C# -> 前端 成功响应
{ "id": 1024, "result": { ... } }

// 3. C# -> 前端 错误响应
{ "id": 1024, "error": { "code": "NOT_FOUND", "message": "未找到目标方案" } }

// 4. C# -> 前端 主动事件推送（无 id）
{ "event": "snapshot.slotUpdated", "data": { "slotKey": "helm", "affixCount": 4 } }
```

#### 前端唯一传输隔离层（`src/api/transport.ts` 示意）

```typescript
// 未来迁往 Rust + Tauri v2 时，仅需替换此文件内部实现为 @tauri-apps/api/core 的 invoke/listen
export interface RpcBridge {
  invoke<T = unknown>(method: string, params?: Record<string, unknown>): Promise<T>;
  on(event: string, handler: (payload: unknown) => void): () => void;
}
```

#### 完整 8 组业务 RPC 接口契约（与现有 C# Service 映射）

| RPC 模块 | 核心方法（Method） | 对应 C# Service / Manager | 功能职责 |
| --- | --- | --- | --- |
| **`app.*`** | `app.getBootstrap`, `app.windowControl`, `app.openExternal`, `app.openPath` | `MainWindowViewModel`, `WorldEventService` | 初始化语言/版本/主题、无边框窗控、打开配置文件夹或外链 |
| **`presets.*`** | `presets.list`, `presets.activate`, `presets.delete`, `presets.exportCode`, `presets.importCode` | `IAffixManager`, `ISettingsManager`, `PresetShareCode` | 获取所有构筑预设、一键同步全局拾取过滤、分享码导入导出 |
| **`builds.*`** | `builds.getStudioContext`, `builds.switchVariant`, `builds.downloadD2Core`, `builds.downloadRemote`, `builds.openHubBrowser` | `IBuildsManagerD2Core` 及其他 4 个站点的 `BuildsManager*`, `D2CoreCatalogCache` | 返回完整 S16 构筑详情（装备/技能/巅峰全盘坐标/战争计划树/攻略 HTML/护身符）、切换变体、导入新 BD |
| **`snapshot.*`** | `snapshot.listProfiles`, `snapshot.createProfile`, `snapshot.switchProfile`, `snapshot.deleteProfile`, `snapshot.getDiagnostics`, `snapshot.toggleCapture`, `snapshot.updateAffixValue`, `snapshot.toggleLock`, `snapshot.swapRings`, `snapshot.removeSlot`, `snapshot.clear` | `CharacterSnapshotService`, `CharacterUpgradeDiagnostics` | 多角色档案切换、实机录制开关、成型度/短板/附魔/Boss 掉落诊断、手动改数值与锁槽 |
| **`affixes.*`** | `affixes.getCatalog`, `affixes.getPresetRules`, `affixes.toggleAffix`, `affixes.updateAffixColor`, `affixes.getEnchantPool` | `IAffixManager`, `EnchantPoolService` | 词缀/威能/暗金/徽记/符文全量检索（前端虚拟列表渲染）、过滤规则编辑、附魔池查询 |
| **`guide.*`** | `guide.getSeasonGuide`, `guide.getLootChecklist`, `guide.toggleChecklistItem` | `SeasonGuideService`, `RemoteDataSyncService` | S16 赛季指南分阶段查看、装备掉落速查清单进度保存 |
| **`ocr.*`** | `ocr.getTelemetry`, `ocr.getFeedbackSamples`, `ocr.exportSample`, `ocr.benchmark` | `FarmingTelemetryService`, `PerformanceMonitorService`, `OcrFeedbackRecorder`, `IOcrHandler` | 实时 OCR 耗时、识别率遥测、误识反馈记录与样本回放 |
| **`settings.*` & `overlay.*`** | `settings.getAll`, `settings.save`, `settings.setHotkey`, `overlay.toggle`, `overlay.openToolWindow` | `ISettingsManager`, `ISystemPresetManager`, `IOverlayHandler` | 全部配置即时落盘、热键绑定、控制游戏内原生浮层开关与独立小窗（或逐步吸收进 Web Drawer） |

> **关键设计细节**：`builds.getStudioContext` 一次返回经过 `D2CoreCatalogCache` 补全中文名称、描述、坐标、图标文件名与 `assets.d4c.local` 相对路径的结构化 JSON；前端不再自己解析零散本地 JSON 文件，保持“后端喂结构化数据 + 前端专注极致渲染”的干净分工。

---

## 五、「我的构筑」1:1 对标并超越暗黑核的前端视觉方案

在 HTML/CSS + Canvas 体系下，不再受 WPF 固定网格与字号换行挤压的限制，逐模块落地设计如下：

1. **顶部单行极简伴侣条（`44px`）**：
   - 左侧：职业微标 + 构筑方案下拉器 + `✓ 过滤已同步 / 一键同步过滤` 状态按钮。
   - 右侧：阶段快捷切换 + `● 录制装备 (已采 X/11)` + `实机对比 (成型度 XX%)` 抽屉开关 + `AI 诊断` + 窗体控制按钮。
2. **Tab 1 · 总览（1:1 暗黑核三栏布局 + 实机状态直接叠加）**：
   - **左栏纸娃娃**：高对比职业立绘底图 + 暗金/神话/传奇 3:5 装备槽（直接加载 `https://assets.d4c.local/D4Art/` 真实 3D 贴图与插槽孔点）；**悬停任意部位直接弹出暗黑4原版浮卡**（含太古四角星、回火冰蓝铁砧、精造次数徽章、威能星标与实机对比底部条）；右下角悬浮显示“实机命中率角标”而不破坏暗黑核美观构图。
   - **中栏**：S16 护身符六边形星盘（真实 SVG 轨道 + 套装计数与悬停浮卡）+ 符文之语连接对 + 巅峰序列（显示每个盘的真实图标、旋转角度徽标与雕文圆章，点击直接跳转对应巅峰盘）。
   - **右栏**：清晰变体阶段目录（支持搜索或分组，点击秒切），去掉强行塞在角落的小窗按钮。
3. **Tab 2 · 技能（真正对齐游戏与暗黑核的干净排版）**：
   - 顶部：**单行 6 格主动技能动作条**（48px 图标 + 等级角标 + 专精/附魔角标 + 悬停富文本详情）。
   - 下方：**自适应响应式技能与分支加点矩阵**（Tailwind Grid，按技能类别分组或卡片排列），分支胶囊使用独立 Flex `gap` 与清晰背景边框，**彻底杜绝 WPF 文字压字/叠行问题**。
4. **Tab 3 · 巅峰（HTML5 Canvas 2D 多盘无缝拼接与可交互星盘 — 彻底取代粗糙圆点图）**：
   - 左侧：巅峰盘序列（编号、盘名、**醒目旋转指示 `↻ 顺时针转 1/2/3 次`**、雕文等级、点数统计）。
   - 中央：**全幅可拖拽、滚轮缩放的 HTML5 Canvas 2D 画布**：
     - 支持 **「总览模式（多盘按关口无缝拼接全局图）」** 与 **「单盘聚焦模式」** 一键切换；
     - 用紧凑包围盒裁剪无效黑边（不再出现上方大块空黑导致盘缩成一团的问题）；
     - 节点采用与暗黑4一致的菱形/圆形/雕文槽/关口金属外框；精确高亮**雕文 4 格辐射范围**与黄金连线；
     - **超越暗黑核的伴侣独占功能**：支持右键/勾选**“标记我已点到这”**进度追踪并自动高亮下一步连通关口，悬停任意节点立即浮出完整词条与属性需求统计（如“范围内已买智力：45 / 需求 40”）。
   - 右侧：雕文完整卡片 + 必点传奇/稀有节点清单（点击平滑居中缩放动画定位至该节点）。
5. **Tab 4 · 战争计划（SVG + 交互画布）**：
   - 左侧 9 大玩法树目录 + 点数进度条；右侧交互连线画布完整还原 9 棵树的根节点、菱形枢纽与暗金激活光路，悬停显示 1~3 级详细加成与作者策略总结。
6. **Tab 5 · 攻略说明（暗黑护眼富文本排版）**：
   - 使用 `DOMPurify` 安全清洗后按暗黑4卡片样式渲染作者攻略，保留 `[技能名]` 高亮标签并支持鼠标悬停显示中文技能详情卡（直接复用 `D2CoreCatalogCache` 技能数据）。
7. **Tab 6 · 词缀清单 + 右侧滑出式「实机对比抽屉」**：
   - 清单页用 Flex `wrap` 清晰展示全装备目标词缀（太古/回火/精造图标分明）与缺口；
   - 点击顶部 `实机对比` 滑出独立右侧抽屉（纯 CSS 过渡，无需空域隔离，不卡顿），展示成型度进度条、最大短板、洗词缀建议与定向 Boss 刷取指引。

---

## 六、分阶段落实计划与验收标准

> **预估总工期**：约 **4 ~ 5 个有效工作日**（按先跑通主链路、再逐模块替换清理的节奏推进，全程保留回退开关）。

### Phase 0：前端工程脚手架与 RPC 双壳骨架（0.5 天）
- **任务**：
  1. 在 `web-ui/` 初始化 `Vue 3 + Vite + TypeScript + Tailwind CSS v4 + Pinia + lucide-vue-next`（构建与 npm 缓存指向 `/data/dev/cache/npm`）。
  2. 在 `D4Companion/WebBridge/` 实现 `WebShellWindow`（`WindowChrome` + 全屏 `WebView2` + 托盘复用）、双虚拟域名映射、`WebRpcProtocol` 与 `WebRpcDispatcher`。
  3. 在 `D4Companion/App.xaml.cs` 支持启动参数切换：`--web-ui` 启动新壳，`--legacy-wpf` 保留旧窗口（Phase 0 期间默认先双轨可控验证）。
- **验收标准**：
  - 开发期 `D4C_WEB_DEV_URL` 热更新修改 CSS 后 < 100ms 生效；无边框窗体支持拖顶栏移动、双击最大化、边缘调整尺寸；`app.getBootstrap` RPC 端到端毫秒级返回。

### Phase 1：重构「我的构筑（Build Studio）」全 6 页与实机对比抽屉（1.5 ~ 2 天）
- **任务**：
  1. 实现 `builds.*` 与 `snapshot.*` 全量 RPC Handler 及实时事件推送（`snapshot.slotUpdated`, `snapshot.captureStateChanged`）。
  2. 完成暗黑核风格总览三栏纸娃娃、暗黑4原版浮卡、护身符星盘、符文、单行技能与分组矩阵。
  3. **重点攻关**：实现基于 HTML5 Canvas 2D 的 **多盘拼接 + 滚轮缩放 + 平移 + 雕文范围统计 + 已点打卡** 巅峰画布。
  4. 实现 9 树战争计划、富文本攻略与右侧滑出式实机对比诊断抽屉。
- **验收标准**：
  - 导入 `25I3.json` 等多变体构筑后，6 个页签视觉对齐或超越暗黑核网页版；无任何文字压行、空框或英文泄漏；录制快捷键触发后抽屉实时无刷新更新。

### Phase 2：重构「BD 大厅」与「词缀过滤工作台」（1 天）
- **任务**：
  1. 将 [BuildsHubView](file:///home/ns/workspace/Diablo4/D4Companion/Views/BuildsHubView.xaml) 迁入 Web：`我的方案库` 卡片列表 + 分享码导入 + 一键同步过滤；暗黑核网页抓取仍通过轻量嵌入浏览器子窗口或 WebView 标签完成（与现有 `BuildsManagerD2Core` Selenium/抓包流程对接）。
  2. 将 [AffixView](file:///home/ns/workspace/Diablo4/D4Companion/Views/AffixView.xaml) 迁入 Web：采用虚拟滚动（`@tanstack/vue-virtual`）渲染数千条中文词缀、威能、暗金、噩梦徽记与符文，支持 `Ctrl+F` 秒搜、8 职业色边筛选与部位矩阵勾选。
- **验收标准**：
  - 数千条词缀检索打字零卡顿（帧率 > 60fps）；修改过滤规则后 `AffixPresets-v2.json` 正确落盘，游戏内标框即时生效。

### Phase 3：重构「S16 赛季指南」「设置」「刷图监控」「交易」与主窗口收口（1 天）
- **任务**：
  1. 迁移 `SeasonGuideView`（[SeasonGuide.json](file:///home/ns/workspace/Diablo4/D4Companion/Data/SeasonGuide.json) 与掉落清单联动）、`SettingsView`（分栏设置 + 快捷键录制 + 预设分辨率配置）、`FarmingTelemetryWindow`（OCR 耗时折线与误识反馈导出）与 `TradeView`。
  2. 将旧 WPF 零散工具弹窗（附魔池、装备 A vs B 对比、巢穴首领 AA 车队条、符文 3 合 1 扫描）收口为 Web 内的抽屉或模态卡片，消除“打开一堆小黑窗”的割裂感。
  3. 主壳左侧折叠导航栏内嵌轻量实时“世界事件倒计时条”（地狱狂潮/世界 Boss/军团事件）。
- **验收标准**：
  - 全部主功能在单一现代 Web 窗口内闭环，无需频繁弹窗跳来跳去。

### Phase 4：全量验收、CI 构建集成与旧 WPF 清理（0.5 天）
- **任务**：
  1. 实机多尺寸测试（`900×580` 最小窗口、`1400×860` 默认窗口、125%/150% Windows DPI 缩放）与游戏内实机压测（验证 WebView2 主壳开启时游戏帧率与 OCR 耗时无退化）。
  2. 更新 [D4Companion.csproj](file:///home/ns/workspace/Diablo4/D4Companion/D4Companion.csproj)（将 `WebUI/**` 作为 `Content` 拷贝到输出目录）及 [.github/workflows/windows-release.yml](file:///home/ns/workspace/Diablo4/.github/workflows/windows-release.yml)（增加 `actions/setup-node` 与 `cd web-ui && npm ci && npm run build`）。
  3. 默认启动切换为 `WebShellWindow`，归档或移除已废弃的 WPF 页面 XAML 与旧 ViewModel（保留 `OverlayHandler` 与原生游戏内透明穿透浮层窗口）。
- **验收标准**：
  - `ReviewRunner.exe tests` 全绿；GitHub Actions `Build Windows release` 生成的压缩包可在干净 Windows 10/11 机器解压即用。

---

## 七、工程规范、构建缓存与风险防控

### 7.1 本机 WSL 开发与缓存约束（遵循 `/data/dev` 规范）

- **前端依赖缓存**：通过 `npm config set cache /data/dev/cache/npm` 将 `npm` 下载缓存留在 `/data/dev`，减少 WSL 系统盘占用；`web-ui/node_modules` 放在 WSL ext4 仓库目录中。
- **构建产物隔离**：`web-ui` 打包输出直接面向 `/data/dev/build/diablo4/` 或随 `D4Companion.csproj` 的 `--artifacts-path /data/dev/build/diablo4/review-runner-artifacts` 自动归集，严禁在 `/mnt/d/` 跑跨盘 `npm install`。
- **分发目录保护**：本地调试仍部署至独立目录 `D:\Diablo4Companion-RapidV6-1214`，**绝不覆盖 `D:\Diablo4Companion-zh-CN`**。

### 7.2 技术风险与缓解矩阵

| 风险点 | 具体表现 | 缓解措施 |
| --- | --- | --- |
| **WebView2 事件与内存泄漏** | 窗口关闭/重建未取消事件订阅或大量图像缓存 | 全生命周期仅创建**一个** `WebShellWindow` + 单例 `CoreWebView2Environment`；关闭窗口时先最小化到系统托盘（隐藏而不销毁 WebView2），退出时统一释放订阅。 |
| **UI 线程与后台线程冲突** | 后台截屏/OCR 线程直接调用 `PostWebMessageAsJson` 抛 COM 异常 | 在 `WebEventPublisher` 内部强制通过 `Dispatcher.InvokeAsync(...)` 切回 UI 线程批量发送事件，并对高频遥测做 150ms 节流合并（Throttle）。 |
| **旧版机器缺少 WebView2 Runtime** | 极少数精简版 Win10 启动空白 | 启动前检查 `CoreWebView2Environment.GetAvailableBrowserVersionString()`；缺失时弹窗提示官网 Evergreen 引导安装包，并允许通过 `--legacy-wpf` 参数兜底启动。 |
| **游戏内快捷键与网页焦点冲突** | 按热键切回游戏或网页输入框拦截按键 | 游戏内全局热键仍由 C# 原生钩子/热键监听处理；Web 侧输入框聚焦时仅阻止内部 `Ctrl+F` 等网页默认快捷键冒泡。 |
| **D2Core CDN 偶发抽风** | 首次加载外部图标失败 | 由 C# 端 `D2CoreAssetCache` 异步拉取并落盘到 `Config/Cache/D4Art/`，并通过 `assets.d4c.local` 提供；前端 `<img @error>` 带暗黑4通用SVG剪影兜底，不出现破图框。 |

---

## 八、未来向 `Rust + Tauri v2` 平滑演进路线

完成本方案后，项目代码已经天然切成**可独立替换的左右两半**：

1. **前端资产零浪费**：整个 `web-ui/` 目录（约占本次工作核心的 UI/交互/Canvas 巅峰渲染）**不需要重写任何页面组件**；只需把 `src/api/transport.ts` 从 `window.chrome.webview` 改为 `@tauri-apps/api/core` 的 `invoke()` / `listen()`，把 `https://assets.d4c.local/` 替换为 Tauri 的 `convertFileSrc()` 协议即可。
2. **后端按需渐进迁移**：若后续决定追求 **25MB 单包 + 0.4s 启动 + 零 GC**：
   - 第一批迁移：配置读写、BD 解析导入、赛季指南与 RPC 壳；
   - 第二批迁移：`windows-rs` DXGI 截屏 + `ort`（ONNX Runtime）PP-OCRv6 + 词缀匹配；
   - 第三批迁移：独立轻量 Win32 / Direct2D 游戏内透明穿透浮层。

---

## 九、待确认项（开工 Phase 0 前最后对齐）

1. **前端技术栈**：确认为 **Vue 3 + Vite + TypeScript + Tailwind CSS v4 + Pinia**（社区配套与暗黑核同源生态最契合）。
2. **浮层边界**：确认 **主窗口 100% WebView2，游戏内实时标框与跟点浮层保留现有轻量原生窗口**，不拿 WebView2 强画游戏内悬浮框。
3. **交付节奏**：按 **Phase 0（骨架）→ Phase 1（「我的构筑」全 6 页 + Canvas 多盘巅峰 + 实机抽屉）** 优先交付，第一周即可在真实游戏窗口体验新版界面。
