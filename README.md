# Codex Manager 0.1.4 · Windows x64 开发试用版

本地 WPF 多开管理器。独立 EXE 包含 .NET 10 桌面运行时，无需 Python、WebView、浏览器或本地管理网页。仍需安装兼容的 Codex 客户端。本版未进行数字签名，请根据来源和校验值确认文件，勿关闭 Windows 安全功能。

## 第一次使用

1. 将压缩包完整解压到独立目录，例如 `D:\Codex-Manager\release`。以日常使用 Codex 的 Windows 用户运行。保留原管理器和实例目录，不要让两个管理器同时发送操作。
2. 双击 `CodexManager.exe`。程序优先探测 `D:\Codex-Instances`。不存在时使用 `%LOCALAPPDATA%\CodexManager\Instances`。若旧实例位于其他盘，在「系统设置」中选择包含 Codex-B 的上级文件夹。选择可信的本机目录。
3. 核对「接入已有实例」列表。确认后将旧版 `Manager\instances.json` 及有效实例目录登记到新版 SQLite，保留原目录和归档标记。取消后可再次扫描。首次接入不会写回旧索引。目录不完整、存在重定向或索引损坏时，先检查原目录，不要用新建实例覆盖。
4. 主账号固定为系统默认实例 Codex A，保护绑定内部编号。即使重命名，单独和批量都无法删除。无独立 Profile 参数的窗口需要人工核实标题和 PID，进程重启后重新确认。如果标题无法辨认，请取消。默认实例不一定能被所有客户端版本识别。
5. 先创建一个测试实例，检查 Home、Profile 和独立登录，再测试 B、C 同时工作。不要直接在重要任务中测试关闭。客户端登录、凭据存储及多开行为取决于具体版本，目录隔离本身不能证明账号凭据完全隔离。
6. 启动时优先尝试 WindowsApps 中的 `codex-desktop.exe`，再尝试 `chatgpt-desktop.exe`。窗口扫描支持 ChatGPT.exe 和带有相邻 resources/app.asar 的 Codex.exe。进程探测每 5 秒更新，F5 手动刷新，Ctrl+K 搜索，Esc 清除筛选。

## 高频操作

- 同时启动多个实例时使用「批量操作」，只对未运行项发启动请求。点击「定位窗口」尝试恢复并置前。Windows 可能阻止置前，请检查任务栏。
- 「排列窗口」作用于当前筛选结果中的可控窗口，批量模式下只处理所选项。点击侧栏「窗口布局」将布局区移至顶部并保留当前筛选和勾选。点击布局预设立即排列，「应用布局」可以重复执行，执行结果显示在布局区内。支持左右、上下、左主右辅（主窗口占 60%），三个及以上窗口还可自动平铺。每实例仅处理一个主窗口。布局以管理器所在显示器的工作区为准。程序等待窗口还原，执行移动并核对实际位置，未匹配时重试一次。窗口最小尺寸、缩放和系统焦点策略可能影响实际布局。
- 关闭仅发送 WM_CLOSE。仍驻留托盘时显示「无窗口」，请通过客户端自行退出。退出管理器不会主动关闭 Codex。
- 删除普通实例前需确认其已退出。删除只移入新版回收站，保留 Home、Profile、登录数据和旧版清单。可以撤销或从回收站恢复。无物理清理及注销账号功能。
- 「额度中心」和卡片菜单支持手动查询。通过官方 [Codex App Server](https://developers.openai.com/codex/app-server/) 的 `account/read` 和 `account/rateLimits/read` 查询 ChatGPT 订阅额度，优先读取 `rateLimitsByLimitId.codex`，兼容 `rateLimits`。API Key 登录无法查询该订阅额度。可在设置中选择来自可信来源的官方原生 codex.exe。点击查询直接启动临时 app-server，无二次确认。优先使用手动配置的独立 CLI，其次使用随包附带的官方 CLI，最后检查 npm 默认全局目录。跳过 WindowsApps 路径。请保留与管理器同级的 cli 文件夹，其中包含从 @openai/codex 0.180.0-win32-x64 提取的未修改 codex.exe 和许可文件。管理器会在启动随附 CLI 前核对 SHA-256。失败原因显示在主窗口底部。客户端自身可能访问网络、载入配置及更新本地状态。仅查询可信环境。默认实例采用 CLI 默认目录，其他实例使用各自 Home。必须核对脱敏身份是否与桌面端一致。数值是带查询时间的内存快照，非实时，切换登录后请重新查询。未查询时卡片提供直接查询入口。低额度阈值为 20%。
- 「环境模板」可保存一份非敏感的开发规范。仅在新建时明确勾选后写入新实例 Home 下的 AGENTS.md。不会复制凭据。Skills 只扫描 skills 下一级的 SKILL.md，MCP 仅列出 config.toml 中 mcp_servers 名称，不显示密钥或启动服务。两个页面都支持按名称搜索、按实例筛选和只看差异。
- 「记忆中心」仅保存每个根目录的一份本地笔记，支持追加导入文本和导出 Markdown。笔记使用当前用户的 Windows DPAPI 加密，明文导出需妥善保管。没有写入 Codex 内置记忆或 OpenViking。
- 管理器索引、设置和笔记位于 `%LOCALAPPDATA%\CodexManager\catalog.db`，模板、名称和路径是明文。勿将密钥写入模板。回退时退出新版再启动旧版，新版的改名、新增和回收状态不会反向同步。默认存储可能包含真实实例，请勿删除整个 CodexManager 数据文件夹。

## 验证范围

本版由 Linux .NET SDK 10.0.405 交叉编译，尚未在 Windows GUI 和现有账号上运行。核心检查结果见 docs/test-output.txt。包含独立空目录调用 codex-cli 0.172.0-alpha.2 的 initialize 和 account/read；38 项检查通过，成功额度采用模拟协议响应。桌面端运行、已登录额度和真实隔离效果待 Windows 试用确认。没有实现自动额度轮询、系统托盘、跨实例同步、完整备份或安装更新功能。

Windows 可选自检，在解压目录打开 PowerShell，执行以下命令。返回 0 表示界面加载、模拟实例选择保护、布局按钮点击和 DPAPI 往返在该机器上通过。自检不启动真实 Codex。

```powershell
(Start-Process -FilePath .\CodexManager.exe -ArgumentList '--smoke-test' -Wait -PassThru).ExitCode
```

## 从源码构建

安装 .NET 10 SDK，进入源码目录执行 `dotnet build CodexManager.sln -c Release` 和 `dotnet run --project tests -c Release`。可加 `-- --empty-cli <本机可信的原生 Codex CLI 路径>` 做额外空目录协议检查。Windows 上可运行 `tools\publish.ps1` 进行构建、测试、管理器单文件打包与自检，并从 npm 下载和校验随附 CLI，从 GitHub 下载许可文件。第三方许可见 docs/THIRD-PARTY.txt 和 docs/LUCIDE-LICENSE.txt。
