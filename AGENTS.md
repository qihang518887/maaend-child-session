# MaaEnd 桌面分身：仓库维护指南

## 从哪里改

这是 Windows 桌面宿主，不是 MaaEnd 本体。两份独立的 .NET Framework 4.8 EXE 共用 `SessionShared.cs` 源码，不需要另发 DLL；仓库没有 `.csproj`、解决方案或自动化测试项目。

- `ChildSessionHost.cs` 和 `MaaEndDiscovery.cs` 只负责后台宿主和应用发现。`maaend后台.exe` 必须能单独运行，不调用维护 EXE 或 BAT；不要把环境检测、RDP 修复、保存密码移回宿主。
- `MaintenanceTools.cs` 是 `MaaEnd-Tools.exe` 的入口。用户双击 `环境检测.bat` / `一键开启RDP.bat` / `一键免密.bat`，对应 `--check` / `--fix-rdp` / `--setup-cred`。BAT 通过 `%~dp0` 定位同目录工具，保留退出码，保持 UTF-8 无 BOM、CRLF；用用户语言说明双击入口，不要求用户输入命令。
- 两份 EXE 的 `app.manifest` 均使用 `asInvoker`；不要仅为 GUI 启动方便而让只读检测也必须提权。
- 连接与事件看 `RdpActiveXControl`；窗口、托盘及连接状态看 `MainForm`。`Connected` 只表示通道接通，不代表已有可启动程序的子会话。
- WTS 会话查询在 `NativeMethods`，定向启动在 `ChildLauncher`。改启动或注销时核对目标是当前有效的子会话，不是宿主会话。启动路径还有拖放、CLI 和第二次运行宿主三个入口，不能只查按钮。
- 密码由 `CredentialStore` 用当前用户的 DPAPI 处理。不要读取、打印、提交或打包工作目录中的 `session_cred.dat`。EXE 和 ZIP 仅作为 GitHub Release 附件，不纳入 Git。打包使用明确的文件清单，不要打包整个工作目录。

## 仅随 Release 分发的工具

家庭版转专业版和 HWID 激活是有意保留的可选功能，不是宿主依赖。`修复家庭版RDP.bat` 与 `HWID_Activation.cmd` 只随 GitHub Release 分发，不提交到 Git，也不并入宿主源码。制作 Windows 发布包时，将两份本地文件成对列入打包清单，并核对 ZIP 实际包含两者；不要因为源码检出中没有它们就删除该功能。普通 RDP 检测和配置脚本仍在仓库中维护。

Windows ZIP 的完整白名单是 `maaend后台.exe`、`MaaEnd-Tools.exe`、`环境检测.bat`、`一键开启RDP.bat`、`一键免密.bat`、`修复家庭版RDP.bat`、`HWID_Activation.cmd`、`README.md`。八个文件放在同一层；对照 ZIP 条目逐项核实，不打包构建目录。可另发独立后台 EXE。

## 怎样验证

在仓库根目录用 PowerShell 和已安装的 Windows Framework 编译器做编译检查（不启动宿主）：

```powershell
$out = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ("MaaEnd-build-{0}" -f [guid]::NewGuid()))
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$common = '/nologo','/target:winexe','/codepage:65001','/win32manifest:app.manifest','/win32icon:MaaEndHost.ico','/reference:System.Security.dll'
& $csc @common /reference:Microsoft.CSharp.dll "/out:$out\maaend后台.exe" ChildSessionHost.cs MaaEndDiscovery.cs SessionShared.cs
if ($LASTEXITCODE) { throw '后台编译失败' }
& $csc @common /reference:System.ServiceProcess.dll "/out:$out\MaaEnd-Tools.exe" MaintenanceTools.cs SessionShared.cs
if ($LASTEXITCODE) { throw '维护工具编译失败' }
```

检查 `$LASTEXITCODE`，结束后只清理本次生成的临时 EXE。没有编译器先说明缺什么，不自行安装。编译通过不等于验证了 RDP ActiveX、托盘恢复或子会话定向启动。

维护工具的 `--check` 是只读环境检测；不要把无参数运行后台 EXE 当成冒烟测试，它会尝试启用并连接 Child Session。涉及真实登录、启动游戏、注销、写凭据、修复 RDP 或更改 Windows 版本与激活的验证，须先获用户同意，在指定 Windows 环境中进行。

# Ponytail, lazy senior dev mode

- 先读实际调用路径，比较常规方案和 Windows / .NET 已有机制；涉及平台能力时查官方文档，区分已确认语义和待实机验证的兼容性。
- 做最小完整改动，优先使用已有实现或原生 API，不为拆文件或减少几行重复而新增框架、依赖或抽象层。
- 修复前查全调用方，在共享根因处改一次；验证用户可见行为和退出状态。内部输入默认合法，失败应在能采取行动的边界明确报告，不用静默兜底伪装成功。
