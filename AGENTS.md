# Diablo4Companion 仓库指引

- 修改界面、浮层、交互或动效前，先读并遵循规范：
  - **Web 前端（`web-ui/` 与 `WebBridge/`）**：强制先读并遵循[Web 前端设计系统与交互规范](docs/web-ui-design-system.zh-CN.md)及[Web 前端重构架构方案](docs/web-ui-refactor-plan.zh-CN.md)（严格使用 `tokens.css` 语义令牌与 `ui/`、`d4/` 标准组件，过审 `/__gallery` 与静态规范检查）。
  - **游戏内原生浮层与旧版 WPF 视图**：遵循[界面设计规范](docs/ui-design.zh-CN.md)。新增界面优先沿用对应规范中的信息层级、配色、输入方式和动效规则。
- 验证界面改动时，用 Windows 上的实际窗口检查默认尺寸和最小尺寸，并按设计规范记录受影响的交互耗时。游戏内性能需要单独的实机记录。

## 本机 WSL 编译、测试与 Windows 启动规范

- **环境与缓存（`/data/dev` ext4 数据盘）**：大规模构建前先用 `findmnt --mountpoint /data/dev` 确认数据盘已挂载；编译/测试优先 `source /data/dev/tmp/diablo4/gear-env`（统一使用 `DOTNET_ROOT=/data/dev/tools/dotnet-10`、`LD_LIBRARY_PATH=$DOTNET_ROOT/icu/usr/lib/x86_64-linux-gnu`、`DOTNET_CLI_HOME=/data/dev/cache/dotnet/diablo4`、`NUGET_PACKAGES=/data/dev/cache/nuget/diablo4`、`TMPDIR=/data/dev/tmp/diablo4`）。严禁把 `.NET` 中间产物 `obj/`/`bin/` 直接写入慢速 `/mnt/d/`。
- **增量编译与快速测试**：
  - 复用 `--artifacts-path /data/dev/build/diablo4/review-runner-artifacts`，常规改动使用 `--no-restore --no-dependencies -c Release -p:EnableWindowsTargeting=true -p:NuGetAudit=false`，仅编译受影响项目（如 `D4Companion.Services.csproj`）并只拷贝变更的 `D4Companion*.dll`（及必要时的 `zh-CN/D4Companion.Localization.resources.dll`）到 Windows 运行目录，不在每次小改后跑全量 `dotnet publish`。
  - 控制台探针与单测直接在 Windows 目录运行：`(cd /mnt/d/tmp/diablo4-review/gear-1214 && ./ReviewRunner.exe ... </dev/null)`。
  - 打包独立 Windows 运行目录时，优先从 `/data/dev/build/diablo4/review-runner-artifacts/bin/D4Companion/release_win-x64/.`（或带 `--no-restore` 的 Release 输出）复制到新目录，绝不覆盖 `D:\Diablo4Companion-zh-CN`。
- **Windows 进程管理与 GUI 启动（防卡死）**：
  - **禁止使用 `tasklist.exe`**（在本机 WSL 互操作下会无限挂起）。
  - **禁止在 Linux 路径下直接用 `cmd.exe /c start`**（不仅会触发 UNC 路径警告，还容易继承 stdio 管道导致命令长期不返回）。
  - 统一先 `cd /mnt/d/<目录>`，再使用 `/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe`（加 `timeout 10` 与 `</dev/null`）：
    - 启动 GUI：`Start-Process -FilePath 'D:\...\D4Companion.exe' -WorkingDirectory 'D:\...'`
    - 检查进程：`Get-Process -Name D4Companion -ErrorAction SilentlyContinue | Format-Table Id,ProcessName,MainWindowTitle,Responding,StartTime -AutoSize`
    - 结束进程：`Stop-Process -Name D4Companion -ErrorAction SilentlyContinue`
