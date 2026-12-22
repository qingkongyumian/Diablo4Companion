请接手 /home/ns/workspace/Diablo4 的 Diablo4Companion 中文版，全程用中文沟通。先读 AGENTS.md、docs/handoff-2026-12-18.zh-CN.md 和 docs/web-ui-verification-2026-12-18.zh-CN.md，特别是最后的复测补记。执行 git status -sb、git log -3 --oneline、git diff --stat，再逐文件查看现有修改。基线是 zh-cn-loot-guide 分支 c62af3bb。该提交 Windows CI 已通过、已归档，未发正式 Release。工作区还有尚未提交的 8 个 C# 文件改动和交接文档，保留全部已有工作。以实际工作区及我的最新反馈为准。不要自行推送、打标签或发布。

上一轮已在独立 Windows 目录 D:\tmp\diablo4-review\check1218 用本机 Release 输出实测，未验收 CI 压缩包。D4Builds 球状闪电三个分支已对照原站，共 30 槽、176 条已填词缀。已修效果缺值、组合 ID 图标选择、空装备分支显示虚假目标槽等问题，调整了威能匹配、分支等待、暗黑核响应唤醒和切页检查。前端 26 项、Windows 137 项通过。截图、脚本、原站快照和 timing1/2/3、report3、recovery 在 /data/dev/tmp/diablo4/run1218/。不要直接复用旧 PID 或调试端口。先核对当前进程路径和调试端口。

请先完整解决两个零装备分支。用交接文档里的链接打开 Mobalytics 的 Dread Claws - AUTO BOMBER 和 InfinityBuilds 的 Tower/Pit Push，对比原站当前分支、站点返回数据、保存 JSON、生成的方案和 builds.getStudioContext。确认原站是否为空、是否继承其他分支、是否存在延迟加载或解析遗漏。只依据证据修复，不自行借用其他分支的装备。若原站确实为空，准确显示空状态。补回归测试，并继续核对其他英文站的双戒、双持、旧名、威能、暗金图标、太古和回火。未知项保留原文，保留原始 ID 和槽位。中文显示独立于 OCR 语言，缺值不编造，词典范围不能当作实装数值。

随后复核重启恢复。上次重启能读到五站本地分支，但 timing3 中首次查找弑神者之冠返回 false。等待页面和方案数据加载后，核对选中方案、阶段、装备和文件，区分渲染时序与真实丢失。补测断网、关闭内置浏览器、写盘失败后旧文件完整性和重试。只有本地保存成功才提示成功。导入速度按首次与页面已打开分别多测几次，分开记录导航、数据就绪、读取分支、解析、落盘、重载和列表刷新。不要把单次网络波动当成稳定优化。

保留左侧唯一主导航、单一阶段下拉框、网站优先的 BD 大厅和暗黑核风格装备布局，不恢复重复入口或默认推荐。修改 Web UI 或 WebBridge 前先读 docs/web-ui-design-system.zh-CN.md 和 docs/web-ui-refactor-plan.zh-CN.md。依 AGENTS.md 核对 /data/dev 挂载与 UUID，使用 gear-env 和增量构建。不要覆盖日常安装目录，不关闭用户窗口。运行适用的前端检查、Windows 测试、组件画廊和 1400×860、900×580 实窗验证。更新验证记录，交付截图、实际核验分支、测试结果、分段耗时和未验证项。遇到限制明确说明，继续其他可验证工作。
