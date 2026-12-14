# 原版怎么识别装备，中文方案怎么选

2026-12-14 · Windows 自包含 Release · i5-13400 · 简中 · 2160p_HSF

## 原版有多快

按 Git 共同祖先 [ea0371eb](https://github.com/josdemmers/Diablo4Companion/tree/ea0371eb2a833b6ed440e584f784c595a29b9e71) 单独编译原版服务，复用本机预设、词库和语言包。中文分支优化前的 Paddle 3866 ms 来自另一组实验，不能归到上游。

1. [抓屏服务](https://github.com/josdemmers/Diablo4Companion/blob/ea0371eb/D4Companion.Services/ScreenCaptureHandler.cs)按设置抓游戏窗口、更新鼠标。默认抓屏间隔 50 ms，处理后额外等待 5 ms。忙时丢掉新到的截图，鼠标挪走后需要等下一次采样。
2. [识别服务](https://github.com/josdemmers/Diablo4Companion/blob/ea0371eb/D4Companion.Services/ScreenProcessHandler.cs#L553)在鼠标附近截取约 2.5 倍框宽、默认下半屏，手柄模式扫全屏。用 Emgu CV 灰度模板找底边，二值化后按分隔线、圆点、插槽拆区。找不到顶部分隔线时会尝试沿用上一件的类型和强度。
3. [OCR 服务](https://github.com/josdemmers/Diablo4Companion/blob/ea0371eb/D4Companion.Services/OcrHandler.cs#L456)使用 Tesseract 引擎池。上部和词缀区域分开读，多行并行，再用词库模糊匹配，通知浮层。原版还显式跳过护身符和封印的词缀识别。

| 本机回放 | 耗时 | 可用结果 |
| --- | --- | --- |
| 对比裤装、魔盒护符各 5 次，原预设 | 67–120 ms | 0/10 定位成功，词缀 OCR 用时为零 |
| 另取每张图底部 700 × 45 像素作临时定位模板，对比图鼠标移到左框附近，各 5 次 | 148–261 ms | 10 次定位成功，类型空、强度 0，未能走通分隔线与类型判断 |
| 固定裁出裤装四行，单测原版 ConvertToText 并行读字 | 首次 831 ms，热态 P50/P95 为 64/98 ms | 有 45.0% 读成 142.0%、13.5% 读成 3.57% 的错误 |

原始样本为缩放的旧截图，预设和游戏版本差异会影响模板。这些结果无法推算原版在匹配的英文界面或当前实机上的成功耗时。第三组仅测读字。以 x=1470、y=682/736/790/847 裁 653 × 52，灰度阈值 100 反色，23 次取末 20 次的最近秩。测试进程退出时 Tesseract 报字典缓存仍有引用。日志在本机 /data/dev/build/diablo4 下的 origcn2、origamu2、calcn、calamu 和 origrows.log。

## 中文优先用哪个

代码默认设置仍为 `Tesseract`，新增中文引擎已收敛为纯原生 C++ **`RapidOCRLite` (v5.0.0a18 C ABI) + `PP-OCRv6`（Apache-2.0 Tiny）**，彻底移除 Windows 原生 WinRT OCR、`PaddleOCR v5` 与 `Microsoft.ML.OnnxRuntime` 依赖（旧配置名称自动平滑迁移到 `RapidOcrV6`）。

- 简中推荐 **`RapidOCRLite · PP-OCRv6`**：先用水平投影与左槽标点/宝石图标过滤剔除干扰行，再把候选行从**彩色原图**纵向拼接为一张紧凑图，交给 `RapidOCRLite` 单次批处理 `DET+REC`；单个已裁单行与徽章则跳过 `det/cls`，直接走 `RPOCR_TASK_REC`（纯 `rec-only`）。
- 同一台 i5-13400 实测：仅识别四行词缀 `REC-only` P50/P95 为 **`23.5 / 34.9 ms`**（快于 Tesseract 四并行 `33.0 / 38.4 ms`）；整件装备清缓存全新帧 `cn-comparison-scaled.png` P50/P95 为 **`316 / 461 ms`**（命中行缓存 `166 / 193 ms`），`yesky-cube-gear-scaled.png` 全新帧 P50/P95 为 **`299 / 336 ms`**（精准读出 `900` 强度与 5 条词缀，并剔除 3 个宝石行）。
- 模型文件直接打包在 `Data/OcrModels/` 下：`PP-OCRv6_det_tiny.onnx`（SHA-256 `f42c0fbd294d95eac1a550e131b277dac97462c8025fa4b6c3cec1b7894bd3d5`）、`PP-OCRv6_rec_tiny.onnx`（SHA-256 `e16e242de5937ad92609223f19bc2aff3727ee40b095f996907c24749bad251b`）与 `ppocrv6_tiny_dict.txt`（6,904 字），以及 `rapidocrlite.dll`。

## 按数据来源区分工具

| 来源 | 可验证实例 | 适合解决什么 |
| --- | --- | --- |
| 游戏内部规则 | [暴雪内置掉落过滤器](https://news.blizzard.com/en-us/article/24267729/prepare-for-the-reckoning-lord-of-hatred-draws-near) | 隐藏、显示或标色掉落，减少逐件查看 |
| 画面与模板 | [Diablo4Companion](https://github.com/josdemmers/Diablo4Companion) | 屏幕可见的装备、位置与数值，依赖缩放、亮度、字体 |
| 无障碍朗读文本 | [暴雪朗读支持](https://news.blizzard.com/en-us/article/23954932/combatting-demons-with-accessibility-in-diablo-iv)、[D4LF 说明](https://github.com/d4lfteam/d4lf#readme) | 有机会绕开字形识别。D4LF 声明需要英文，使用第三方朗读组件传递文本，行高亮还要看画面。未验证中文字段或合规性，未安装 |
| 第三方平台事件 | [Overwolf 更新记录](https://dev.overwolf.com/ow-native/getting-started/changelog/ow-changelog/) | 存在 D4 事件支持，未核实能提供完整装备与天赋，不能据此承诺角色同步 |
| 配装分享与静态数据 | [暗黑核](https://www.d2core.com/)、[Mobalytics](https://mobalytics.gg/diablo-4/planner/builds)、[D4Guides](https://d4guides.gg/en/database/war-plans) | 取得目标方案、节点和攻略，需另外采集角色现状 |
| 公共活动时刻表 | [Helltides](https://helltides.com/worldboss) | 为下一轮刷取提供时间窗口，无需知道角色装备 |
| 进程内存或修改客户端的工具 | [暴雪针对未经许可软件的公告](https://us.forums.blizzard.com/en/d4/t/a-notice-regarding-unauthorized-game-modifying-software-in-diablo-iv/102121/1) | 可能获得画面外状态，面临版本与账号风险。公告明确禁用 TurboHUD4，没有据此推断其具体读取方式 |

浮层只是显示方式，无法证明底层读了内存。建议保留截图主线，下一步先用游戏内置朗读检查简中能否完整念出部位、已装备标志、百分号、小数和词缀范围。只有存在获准的数据接口时才考虑集成。实机验收用不同装备连续悬停，同时记录首个正确结果、漏件率、错槽率和帧时间。未识别的帧单独计失败，避免把快速空返回当作提速。

补充复测见[中英文同口径实测与 Windows 并发诊断](ocr-controlled-benchmark.zh-CN.md)。同一试用版再次回放的 P95 为 859 ms，尚未稳定达到 500 ms。
