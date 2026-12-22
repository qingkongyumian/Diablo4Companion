请接手 /home/ns/workspace/Diablo4 的 Diablo4Companion 中文版，全程使用中文。先完整阅读 AGENTS.md、docs/handoff-2026-12-22.zh-CN.md、docs/web-ui-verification-2026-12-18.zh-CN.md，特别是最后的「12 月 22 日第二轮」。执行 git status -sb、git log -3 --oneline、git diff --stat 和 git diff --check，逐文件核对现有修改。分支 zh-cn-loot-guide，基线 c62af3bb。两轮修复尚未提交，保留全部已修改和未跟踪文件。以我的最新反馈和实际工作区为准。

两个零装备问题已查清。Mobalytics 只有五个真实阶段，额外记录为共享战争计划。InfinityBuilds 的 Tower/Pit Push 确实为空，保留空阶段。四个英文站已支持一个默认关联方案和单一阶段下拉框。工作台切换保留手动规则，大厅重新导入会刷新所选阶段的规则。旧方案和命名副本不得自动清理。上一轮前端 26 项、Windows 148 项通过，四站 12 阶段、重启恢复、双尺寸实窗已验证。

若我没有指定其他优先事项，先优化 D4Builds 和暗黑核首次导入。分别多测进程首次、隐藏后重开、页面已打开三种场景，记录分段耗时和完整数据差异。保留导航编号校验、暗黑核规划器 404 后等待匹配响应的逻辑。验证断网、关窗、切页、只读文件和重试，确保旧文件完整且保存成功后才提示成功。随后核对 Maxroll 的 578784、578858、578864 和英文巅峰盘、雕文中文映射。原始 ID、槽位和未知原文要保留，不猜数值。游戏内 OCR 与浮层性能需要独立实机验证。

改 Web UI 或 WebBridge 前先读 docs/web-ui-design-system.zh-CN.md 与 docs/web-ui-refactor-plan.zh-CN.md。遵守 AGENTS.md 的挂载、缓存和 Windows 进程规范。前端构建完成后再增量编译桌面端，注意同步 Interfaces 等变更 DLL。最新证据在 /data/dev/tmp/diablo4/stages1222/ 和 check1222/。先核对进程路径和端口，不直接复用旧 PID 或窗口句柄。请完成实际修改、回归测试、适用的画廊和 1400×860、900×580 实窗验收，更新验证记录，说明结果和未验证项。不要覆盖日常安装目录，不关闭用户窗口，未经明确指令不要推送、打标签或发布 Release。
