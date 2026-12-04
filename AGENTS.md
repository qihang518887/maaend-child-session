# MaaEnd 桌面分身：仓库维护指南

## 从哪里改

这是 Windows 桌面宿主，不是 MaaEnd 本体。两份独立的 .NET Framework 4.8 EXE 共用 `SessionShared.cs` 源码，不需要另发 DLL；仓库没有 `.csproj`、解决方案或自动化测试项目。

- `ChildSessionHost.cs` 和 `MaaEndDiscovery.cs` 只负责后台宿主和应用发现。`maaend后台.exe` 必须能单独运行，不调用维护 EXE；不要把环境检测、RDP 修复、保存密码移回宿主。
- `MaintenanceTools.cs` 是 `MaaEnd-Tools.exe` 的入口，也存放只有它使用的 `PasswordDialog` 和 `CredentialStore.SavePassword`。无参数启动时显示 1/2/3 菜单（环境检测 / 一键开启 RDP / 一键免密）；不提供公共命令行参数，菜单 2 通过内部提权参数重启。菜单自己申请控制台，结束后保留窗口。
- 两份 EXE 的 `app.manifest` 均使用 `asInvoker`；不要仅为 GUI 启动方便而让只读检测也必须提权。
- 连接与事件看 `RdpActiveXControl`；窗口、托盘及连接状态看 `MainForm`。`Connected` 只表示通道接通，不代表已有可启动程序的子会话。
- WTS 会话查询在 `NativeMethods`，定向启动在 `ChildLauncher`。改启动或注销时核对目标是当前有效的子会话，不是宿主会话；拖放、CLI 和第二次运行宿主三个入口都要一起检查。
- 密码由 `CredentialStore`（读取在 `SessionShared.cs`）用当前用户的 DPAPI 处理。不要读取、打印、提交或打包工作目录中的 `session_cred.dat`。EXE 和 ZIP 仅作为 GitHub Release 附件，不纳入 Git；打包使用明确的文件清单。

## 免密与登录

- **Windows 原生登录、显式代填、UAC 不是一件事。** [Child Sessions 官方说明](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions)：在已有用户会话中启用 Child Session，`Connect` 前设置 `ConnectToChildSession=true` 后自动登录，例外包括父会话以智能卡登录或分身功能未启用。`ClearTextPassword` 是另一条[显式代填路径](https://learn.microsoft.com/en-us/windows/win32/termserv/imstscnonscriptable-cleartextpassword)，不是关闭 Windows 身份验证。UAC 在宿主提权阶段，保存 RDP 密码不能代答。不要为此关闭 NLA、UAC 或全机安全策略。
- **一键免密是主动手段，不是启动前置步骤。** 只有用户愿意保存密码时才用菜单 3；不做首次启动强制输入，也不在登录成功后自动写入凭据——密码无法从 Windows 登录界面读回，可检测的只有 `LoginComplete` 和 WTS 子会话 ID。
- **没有已保存凭据时直接走 Windows 原生登录。** 不设置 `UserName`/`Domain`、不注入密码，也不自建输入框、不拦截启动。原生登录失败时由用户自行决定是否用菜单 3 保存。
- **有凭据时才显式代填。** 通过 `ClearTextPassword` 注入，并按登录身份设置 `UserName`/`Domain`；凭据按用户隔离存放在 `%LOCALAPPDATA%\MaaEndChildSession\session_cred.dat`，只读兼容旧版放在 EXE 旁的 `session_cred.dat`。
- 维护工具菜单 1/3 以当前用户权限运行，只有菜单 2 提权；保存成功仅表示写入成功，解密成功也不等于密码正确。不要把密码或密文带入错误信息、测试或发布包。
- 不要为“自动获取密码”去挂钩 Winlogon、键盘输入或 Windows 凭据管理器。

## 会话、启动与注销

- **无子会话是本机正常状态。** `WTSGetChildSessionId` 空闲时返回 `FALSE / ERROR_NOT_FOUND (1168) / 0xFFFFFFFF`，只读查询应返回“未运行”而不是异常；但不要把 `FALSE` 泛化成“无会话”，真正的查询失败要单独报告。
- **连接失败、断线、登录后等待 ID 是三个状态。** 连接失败可重新连接，ID 同步失败只重查 ID；状态文字的重试动作要和当前状态对应。
- **保留首个可行动的错误。** `FatalError` 之后到达的 `Disconnected` 应追加原因而非覆盖；错误信息带上操作名和错误码，不含密码。
- **核对目标会话后再启动或注销。** 提交前和注销前都复核当前子会话与已知 ID 一致；无法确认时拒绝执行，但应保留“只退出宿主、不注销”的出口。
- **自动启动请求只在成功后消费。** `LaunchMaaEnd` 成功提交后才清除 `_launchMaaEndOnConnect`；失败允许用户重试，已提交则不得因断线、重连或清理失败而自动再开一份。
- **任务提交成功和任务清除失败可以同时发生。** 临时计划任务在 `RunEx` 前复核子会话；`DeleteTask` 失败要带任务名报告“已提交、未清理”，绝不能据此再提交一次，也不扫删其他任务。COM 清理块必须覆盖注册前的异常。

## 窗口与托盘

- `HideToTray` 必须用 `Hide()` 而非最小化；托盘是恢复入口。Explorer 重启时重建图标，永久失败时提示用户再次双击宿主恢复。
- 托盘双击在窗口最小化时也应恢复，不能反过来隐藏。
- 工具栏保持“隐藏至托盘 / 注销分身”两个按钮；状态文字使用按钮以外的空间，长错误不得覆盖按钮。
- 维护工具里的托盘诊断测的是它自己的令牌，不代表已运行宿主；不要为它修改系统完整性标签。

## COM / ActiveX 互操作

- **事件接口只声明实际消费的事件**（当前为 `OnConnected`、`OnLoginComplete`、`OnDisconnected`、`OnFatalError`、`OnLogonError`、`OnAutoReconnected`）。事件走 IDispatch 按 `DispId` 派发，未声明的事件由控件忽略；改动这组声明后必须实机确认仍能收到 `LoginComplete`。
- **IUnknown 接口只声明前缀子集。** `IMsRdpClientNonScriptable` 只保留 `put_ClearTextPassword`，`IMsRdpExtendedSettings` 只保留 `set_Property`；声明顺序必须与原生 vtable 前缀一致，不要插入或调整顺序。
- 不要手工补 `VariantBool` 等封送属性来“对齐 ABI”：当前路径经 IDispatch，`bool` 本来就可用。真正需要精确 ABI 时，用 `tlbimp` 从 `MsTscAx.dll` 生成互操作程序集，一次解决（当前是单文件 `csc` 构建，没有工程文件，暂不引入）。
- 连接参数固定为 `Server=127.0.0.2`、`EnableCredSspSupport=true`、`ConnectToChildSession=true`；去掉 CredSSP 会让调用失败。

## 构建产物的完整性标签（重要）

- 在 AI 工作区或被标记过的目录里生成的 EXE 可能带 **Low 完整性标签**。即使提权，进程令牌仍可能是 Low。
- 症状：连接白屏停在“正在连接”、不弹 Windows 凭据框、写 `%LOCALAPPDATA%` 被拒绝（保存密码失败）。这会被误判成代码 bug。
- 修复：`icacls <构建目录> /setintegritylevel "(OI)(CI)M" /T`。打包脚本（`发布构建\vX.Y.Z\build.ps1`）已在末尾执行。
- 验证：`MaaEnd-Tools.exe` 菜单 1 应显示“完整性=Medium”“信任区域=MyComputer”；出现 Low 或 Internet 就说明没修复。发布 ZIP 不受影响，完整性标签不会进入压缩包。

## 仅随 Release 分发的工具

家庭版转专业版和 HWID 激活是有意保留的可选功能，不是宿主依赖。`修复家庭版RDP.bat` 与 `HWID_Activation.cmd` 只随 GitHub Release 分发，不提交到 Git，也不并入宿主源码。制作 Windows 发布包时，将两份本地文件成对列入清单并核对 ZIP 实际包含两者；不要因为源码检出中没有它们就删除该功能。普通 RDP 检测和配置逻辑在 `MaintenanceTools.cs` 中维护。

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

检查 `$LASTEXITCODE`，结束后只清理本次生成的临时 EXE。编译通过不等于验证了 RDP ActiveX、托盘恢复或子会话定向启动。

发布前用 `build.ps1` 打包，并在目标机上跑一次菜单 1：RDP 监听、Child Session 已启用、完整性 Medium、信任区域 MyComputer 都应通过。涉及真实登录、启动游戏、注销、写凭据、修复 RDP 或更改 Windows 版本与激活的验证，须先获用户同意，在指定 Windows 环境中进行。

# Ponytail, lazy senior dev mode

- 先读实际调用路径，比较常规方案和 Windows / .NET 已有机制；涉及平台能力时查官方文档，区分已确认语义和待实机验证的兼容性。
- 做最小完整改动，优先使用已有实现或原生 API，不为拆文件或减少几行重复而新增框架、依赖或抽象层。
- 修复前查全调用方，在共享根因处改一次；验证用户可见行为和退出状态。内部输入默认合法，失败应在能采取行动的边界明确报告，不用静默兜底伪装成功。
