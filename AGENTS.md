# MaaEnd 桌面分身：仓库维护指南

## 从哪里改

这是 Windows 桌面宿主，不是 MaaEnd 本体。两份独立的 .NET Framework 4.8 EXE 共用 `SessionShared.cs` 源码，不需要另发 DLL；仓库没有 `.csproj`、解决方案或自动化测试项目。

- `ChildSessionHost.cs` 和 `MaaEndDiscovery.cs` 只负责后台宿主和应用发现。`maaend后台.exe` 必须能单独运行，不调用维护 EXE；不要把环境检测、RDP 修复、保存密码移回宿主。
- `MaintenanceTools.cs` 是 `MaaEnd-Tools.exe` 的入口。无参数启动时显示 1/2/3 菜单（环境检测 / 一键开启 RDP / 一键免密）；不再提供公共命令行参数，菜单 2 通过内部提权参数重启。菜单自己申请控制台，结束后保留窗口。用用户语言说明菜单项，不要求用户记忆命令，保留退出码。
- 两份 EXE 的 `app.manifest` 均使用 `asInvoker`；不要仅为 GUI 启动方便而让只读检测也必须提权。
- 连接与事件看 `RdpActiveXControl`；窗口、托盘及连接状态看 `MainForm`。`Connected` 只表示通道接通，不代表已有可启动程序的子会话。
- WTS 会话查询在 `NativeMethods`，定向启动在 `ChildLauncher`。改启动或注销时核对目标是当前有效的子会话，不是宿主会话。启动路径还有拖放、CLI 和第二次运行宿主三个入口，不能只查按钮。
- 密码由 `CredentialStore` 用当前用户的 DPAPI 处理。不要读取、打印、提交或打包工作目录中的 `session_cred.dat`。EXE 和 ZIP 仅作为 GitHub Release 附件，不纳入 Git。打包使用明确的文件清单，不要打包整个工作目录。

## 后台审查基线：v1.0.4 / `192d0a7`

以下是**已发布版本的行为与待修项**，不是已完成的修复。修改后用对应回归替换旧结论。范围为后台 ActiveX、窗体与托盘、WTS、启动任务、应用发现、命令入口及共享身份/凭据代码；不把维护工具或可选的 Release 工具列为宿主缺陷。

### 免密：分清三道关，不把本机结果外推

- **Windows 原生登录、显式代填、UAC 不是一件事。** [Child Sessions 官方说明](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions)描述的是在已有用户会话中启用 Child Session，在 `Connect` 前设置 `ConnectToChildSession=true` 后自动登录，列出的例外包括父会话以智能卡登录或分身功能尚未启用。它不要求所有人先交出 Windows 密码。`ClearTextPassword` 是另一条[显式代填路径](https://learn.microsoft.com/en-us/windows/win32/termserv/imstscnonscriptable-cleartextpassword)，不是关闭 Windows 身份验证。UAC 则出现在宿主提权阶段，保存 RDP 密码不能代答。
- **本机实测，无密码**（未读真实凭据、未启动 MaaEnd）：Child Session 已启用，组策略未设置 `fPromptForPassword`、监听器值为 `0`。发行版连接参数传空密码，12 秒内未收到 `LoginComplete`、无子会话 ID；保持 CredSSP 开启，只去掉显式用户名及域，出现 `CredentialUIBroker` 的“Windows 安全中心”；再将 `127.0.0.2` 换为 `localhost`，结果相同。本控件上不显式启用 CredSSP（默认 `false`）时，测试调用返回 `0x80070057`。这些结果否定了“只删用户名或换地址就好”，**不能**证明 Windows 有缺陷、某条策略是根因、所有机器均需密码，或代填必定成功。不要为此关闭 NLA、UAC 或全机安全策略。
- **当前实现的局限。** `RdpActiveXControl.ConnectChild` 固定 `Environment.UserName` 和本地域 `.`，不能假定这代表所有域/云账户的登录身份；有密码时若 COM 接口转换返回 null 会悄悄跳过代填。“彻底免除弹窗”的代码注释没有依据。`MainForm.OnShown` 遇到旧凭据损坏会直接关窗，即使用户只想走原生连接。建议把“凭据不存在 / 损坏 / 接口不可用 / 已交给控件 / 登录成功”分开处理；损坏时允许用户选择不代填继续，勿自动覆盖或删除原文件。
- **维护工具只负责保存。** 菜单 1/3 以当前用户权限运行；只有菜单 2 通过 `CanRun` 提权。当前用户 DPAPI 与个人 `%LOCALAPPDATA%` 写入本身不要求管理员。保存成功仅表示写入成功，诊断能解密也不等于密码正确。不要把密码或密文带入错误信息、测试或发布包。
- **验收分别记结果。** 对照时保持同一台电脑、同一父会话/账户及相同 EXE 信任区域，一次改变一个认证设置。分别记录窗口归属、ActiveX 原始事件、`LoginComplete`、WTS 子会话 ID；通道 `Connected` 不算免密成功。显式代填的结果需另行获准、由用户输入测试账户凭据验证，不能用前面的空密码实验代替。

### 会话与启动：优先按用户后果修复

1. **空闲被报成错误，会波及退出和延迟登录。** 本机无子会话时，只读实测 `WTSGetChildSessionId` 返回 `FALSE / ERROR_NOT_FOUND (1168) / 0xFFFFFFFF`，发行版 `--status` 返回 1 而非 `STOPPED`。`NativeMethods.GetChildSessionId` 在看 ID 前就抛异常；因此 `OnLoginComplete` 可能第一次查询就结束，不会等满 15 秒，`DoLogoffAndExit` 也到不了“无分身，仅退出”分支（点 × 又会隐藏）。在共享查询处精确区分本机已验证的“未找到”和真正查询失败，不要泛化为 `FALSE => 无会话`，失败输出参数也不能单独作为依据。回归：空闲、延迟出现、拒绝访问、目标是宿主、注销前目标变化。
2. **拖放报了“操作已终止”，却可能改变稍后自动启动的程序。** `MainForm` 的拖放回调先覆盖 `_customMaaEndPath` 再调用 `LaunchMaaEnd`；若登录尚未就绪，后者拒绝本次操作，但登录完成后可能自动打开刚拖入的程序而非原选择。先确认会话就绪再接受/替换目标，或明确提示已排队；不能报拒绝却留有副作用。

3. **快捷方式的确认和执行不是同一份数据。** `ResolveMaaEndPath` 读取 `.lnk` 后丢弃解析结果，仅返回链接路径，解析失败还被 `catch { }` 抹成“找不到”。`ChildLauncher.Launch` 在可能相隔一次登录后重新读取；链接变化会改变最终 EXE、参数或工作目录。应传递用户选择时解析出的同一份启动信息，提交前只复核文件与会话。已支持的参数和工作目录不能丢。
4. **提权早于命令分发。** `Program.Main` 对 `--status` 也调用 `Startup.CanRun(..., true)`，因而读状态可能先出 UAC。只读查询应先按当前身份尝试，权限失败与无会话分开；恢复窗口要单独处理事件的访问权限，不能为了省提示而放宽全部 IPC 权限。保留修改系统、创建任务时的同账户保护。
5. **任务提交成功和任务清除失败可以同时发生。** `ChildLauncher.Launch` 创建隐藏的临时计划任务，`RunEx` 前复核子会话是对的。`DeleteTask` 失败却只写 stderr，双击用户通常看不到残留任务名；注册前的异常也绕开现有 COM 清理块。失败应带上具体阶段和任务名，明确“已提交、未清理”；绝不能据此再提交一次，也不扫删其他任务。
6. **几个入口的能力并不等价。** `--launch-game` 只看 C/D 盘的八个固定路径、取第一个，不能据此断定自定义安装不存在。`ShowExistingHost` 的事件 `Set()` 成功只表示已发通知；`RestoreCurrentWindow` 当时若没有窗体会直接返回，不代表用户已看到窗口。按各自实际语义提示，优先支持显式选定路径和现有窗口，不静默改开另一个副本。
7. **发现流程把用户锁在全盘扫描里。** `MaaEndDiscovery.Find` 的分层查找和跳过无权访问目录值得保留，但进入 `ScanRoots` 后必须扫完才展示候选，选择器没有“浏览”。给已知位置的用户提供直接选 EXE 并取消扫描的入口，比另建索引或自动执行首个同名文件更合适。无调用者的无参 `Find()` / 无令牌 `ScanRoots(roots)` 可随相关修改删去，不必为拆文件单做重构。


### 窗口、ActiveX 与托盘：恢复动作必须与故障对应

- **连接失败、断线、登录后等待 ID 是三个状态。** `StartConnection` 只从 `OnShown` 调用；状态文字的重试只执行 `OnLoginComplete`（重查 ID），`OnConnectionLost` 又把它关闭。再次双击只恢复旧窗口，不重新连接。连接失败时应能重新连接，ID 同步失败时只重查 ID；即使无法核实目标，也应允许明确选择“只退出宿主，不注销”。不要以放宽目标校验来换取能退出。
- **自动启动请求过早消费。** `OnLoginComplete` 在 `LaunchMaaEnd` 复核会话、路径和提交任务之前清掉 `_launchMaaEndOnConnect`。提交失败不能当完成，应允许用户手动重试；已提交则绝不因断线、重连或任务清理失败而自动再开一份。
- **保留首个可行动的错误。** `ConnectChild` 反射设置多个 COM 属性，`StartConnection` 却只显示外层 `ex.Message`。应保留失败操作名、内部异常和 HRESULT（不含属性里的密码）；`FatalError` 后到的 `Disconnected` 应追加原因而非覆盖。`OnAuthenticationWarningDisplayed` / `Dismissed` 当前为空，有事件时可以提示在等 Windows 窗口，**不是**用来判断所有密码框或密码是否正确。
- **状态文字不能与按钮争位置。** 工具栏用自动宽度标签和固定坐标按钮，长错误和末尾的“点击重试”会进入按钮区域。让标签使用按钮以外的空间、能看到完整错误；保持工具栏只有隐藏与注销两个按钮。
- **托盘是恢复入口，不是隐藏的前置条件。** `HideToTray` 用 `Hide()` 而非最小化，必须保留。图标登记长期失败时，重试无法解释权限不匹配；首次失败应告诉用户“再次双击后台可恢复”，Explorer 重启时仍要重建图标。维护工具测到的是自己的令牌，不是正在运行的宿主；不要为此修改系统完整性标签。

代码定位：[WTS 查询](ChildSessionHost.cs#L19-L40) · [控件连接](ChildSessionHost.cs#L145-L192) · [任务提交](ChildSessionHost.cs#L234-L296) · [窗口与会话状态](ChildSessionHost.cs#L381-L537) · [发现、选取与启动](ChildSessionHost.cs#L541-L639) · [隐藏与注销](ChildSessionHost.cs#L642-L710) · [命令与单实例分发](ChildSessionHost.cs#L716-L873) · [目录扫描](MaaEndDiscovery.cs#L93-L117) · [凭据与提权](SessionShared.cs#L26-L97)。

## 仅随 Release 分发的工具

家庭版转专业版和 HWID 激活是有意保留的可选功能，不是宿主依赖。`修复家庭版RDP.bat` 与 `HWID_Activation.cmd` 只随 GitHub Release 分发，不提交到 Git，也不并入宿主源码。制作 Windows 发布包时，将两份本地文件成对列入打包清单，并核对 ZIP 实际包含两者；不要因为源码检出中没有它们就删除该功能。普通 RDP 检测和配置逻辑在 `MaintenanceTools.cs` 中维护。

Windows ZIP 的完整白名单是 `maaend后台.exe`、`MaaEnd-Tools.exe`、`修复家庭版RDP.bat`、`HWID_Activation.cmd`、`README.md`。五个文件放在同一层；对照 ZIP 条目逐项核实，不打包构建目录。可另发独立后台 EXE。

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

维护工具的菜单 1（环境检测）是只读环境检测；不要把无参数运行后台 EXE 当成冒烟测试，它会尝试启用并连接 Child Session。涉及真实登录、启动游戏、注销、写凭据、修复 RDP 或更改 Windows 版本与激活的验证，须先获用户同意，在指定 Windows 环境中进行。

# Ponytail, lazy senior dev mode

- 先读实际调用路径，比较常规方案和 Windows / .NET 已有机制；涉及平台能力时查官方文档，区分已确认语义和待实机验证的兼容性。
- 做最小完整改动，优先使用已有实现或原生 API，不为拆文件或减少几行重复而新增框架、依赖或抽象层。
- 修复前查全调用方，在共享根因处改一次；验证用户可见行为和退出状态。内部输入默认合法，失败应在能采取行动的边界明确报告，不用静默兜底伪装成功。
