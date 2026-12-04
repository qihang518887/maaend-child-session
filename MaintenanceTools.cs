using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
namespace MaaChildHost
{
    internal static partial class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SessionInfo { public int Id; public IntPtr StationName; public int State; }
        [DllImport("wtsapi32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool WTSEnumerateSessionsW(IntPtr server, int reserved, int version, out IntPtr sessions, out int count);
        [DllImport("wtsapi32.dll")]
        private static extern void WTSFreeMemory(IntPtr memory);
        public static bool IsRdpListening()
        {
            IntPtr sessions;
            int count;
            if (!WTSEnumerateSessionsW(IntPtr.Zero, 0, 1, out sessions, out count))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                int size = Marshal.SizeOf(typeof(SessionInfo));
                const int WTSListen = 6;
                for (int i = 0; i < count; i++)
                {
                    var entry = (SessionInfo)Marshal.PtrToStructure(IntPtr.Add(sessions, i * size), typeof(SessionInfo));
                    if (entry.State == WTSListen && string.Equals(Marshal.PtrToStringUni(entry.StationName), "RDP-Tcp", StringComparison.OrdinalIgnoreCase)) return true;
                }
                return false;
            }
            finally { WTSFreeMemory(sessions); }
        }
        [DllImport("wtsapi32.dll", SetLastError = true)]
        public static extern bool WTSIsChildSessionsEnabled([MarshalAs(UnmanagedType.Bool)] out bool enabled);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool AllocConsole();
        [DllImport("kernel32.dll")]
        public static extern bool SetConsoleOutputCP(uint codePage);
    }
    internal static partial class CredentialStore
    {
        public static void SavePassword(string password)
        {
            byte[] plainBytes = Encoding.UTF8.GetBytes(password);
            byte[] cipherBytes = ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
            string path = GetCredFilePath();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, cipherBytes);
        }
    }
    public class PasswordDialog : Form
    {
        public string EnteredPassword { get; private set; }
        public bool RememberPassword { get; private set; }
        private TextBox _txtPassword;
        private CheckBox _chkRemember;
        public PasswordDialog(bool saveOnly = false)
        {
            Text = saveOnly ? "保存桌面分身登录凭据" : "重设桌面分身登录凭据";
            ClientSize = new Size(380, 190);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            Label lblInfo = new Label {
                Text = "请输入当前账户 (" + Environment.UserName + ") 的本地登录密码：\n(该密码仅用于本地 Child Session 原生注入认证)",
                Location = new Point(20, 15),
                Size = new Size(340, 36)
            };
            _txtPassword = new TextBox {
                Location = new Point(20, 60),
                Width = 340,
                UseSystemPasswordChar = true
            };
            _chkRemember = new CheckBox {
                Visible = !saveOnly,
                Text = "记住密码（取消勾选会清除已保存的凭据）",
                Location = new Point(20, 95),
                Width = 340,
                Checked = true
            };
            Button btnOk = new Button { Text = saveOnly ? "保存" : "确定", Enabled = false, Location = new Point(190, 140), Width = 80, Height = 28, DialogResult = DialogResult.OK };
            _txtPassword.TextChanged += (s, e) => btnOk.Enabled = _txtPassword.TextLength > 0;
            Button btnCancel = new Button { Text = "取消", Location = new Point(280, 140), Width = 80, Height = 28, DialogResult = DialogResult.Cancel };
            btnOk.Click += (s, e) => {
                EnteredPassword = _txtPassword.Text;
                RememberPassword = _chkRemember.Checked;
                Close();
            };
            Controls.Add(lblInfo);
            Controls.Add(_txtPassword);
            Controls.Add(_chkRemember);
            Controls.Add(btnOk);
            Controls.Add(btnCancel);
            AcceptButton = btnOk;
            CancelButton = btnCancel;
        }
    }
    internal static class TrayDiagnostics
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string title);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern Microsoft.Win32.SafeHandles.SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(Microsoft.Win32.SafeHandles.SafeProcessHandle process, uint access, out Microsoft.Win32.SafeHandles.SafeAccessTokenHandle token);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(Microsoft.Win32.SafeHandles.SafeAccessTokenHandle token, int type, IntPtr buffer, int size, out int needed);

        private static int IntegrityRid(Microsoft.Win32.SafeHandles.SafeAccessTokenHandle token)
        {
            const int TokenIntegrityLevel = 25;
            int size;
            GetTokenInformation(token, TokenIntegrityLevel, IntPtr.Zero, 0, out size);
            if (size == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (!GetTokenInformation(token, TokenIntegrityLevel, buffer, size, out size)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                // TOKEN_MANDATORY_LABEL.Label.Sid 是 S-1-16-<完整性 RID>。
                string sid = new SecurityIdentifier(Marshal.ReadIntPtr(buffer)).Value;
                return int.Parse(sid.Substring(sid.LastIndexOf('-') + 1), CultureInfo.InvariantCulture);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private static int PrintProcess(string label, uint pid, out SecurityIdentifier user, out uint session)
        {
            if (!NativeMethods.ProcessIdToSessionId(pid, out session)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            Console.Write("  {0}：PID={1} 会话={2} ", label, pid, session);
            using (var process = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid))
            {
                if (process.IsInvalid) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                Microsoft.Win32.SafeHandles.SafeAccessTokenHandle token;
                if (!OpenProcessToken(process, 8 /* TOKEN_QUERY */, out token)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                using (token)
                using (var identity = new WindowsIdentity(token.DangerousGetHandle()))
                {
                    user = identity.User;
                    string account;
                    try { account = identity.Name; } catch (IdentityNotMappedException) { account = user.Value; }
                    int rid = IntegrityRid(token);
                    string level = rid >= 0x5000 ? "Protected 或以上" : rid >= 0x4000 ? "System" : rid >= 0x3000 ? "High" : rid >= 0x2100 ? "Medium+" : rid >= 0x2000 ? "Medium" : rid >= 0x1000 ? "Low" : "Untrusted";
                    Console.WriteLine("账户={0} 完整性={1} (0x{2:X})", account, level, rid);
                    return rid;
                }
            }
        }

        public static void Print()
        {
            Console.WriteLine("[托盘权限] 请从主桌面运行；以下是本次诊断进程与其桌面任务栏的快照，不是已运行宿主的令牌。");
            try
            {
                SecurityIdentifier selfUser, trayUser;
                uint selfSession, traySession, trayPid;
                int self = PrintProcess("诊断进程", NativeMethods.GetCurrentProcessId(), out selfUser, out selfSession);
                IntPtr window = FindWindow("Shell_TrayWnd", null);
                if (window == IntPtr.Zero) { Console.WriteLine("  当前桌面未找到任务栏，无法比较。请在主桌面 Explorer 就绪后重查。"); return; }
                if (GetWindowThreadProcessId(window, out trayPid) == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                int tray = PrintProcess("任务栏 Explorer", trayPid, out trayUser, out traySession);
                if (!selfUser.Equals(trayUser) || selfSession != traySession) Console.WriteLine("  账户或会话不同；请检查启动宿主时是否使用了其他管理员账户或其他桌面。");
                if (self < tray) Console.WriteLine("  诊断进程低于任务栏。若实际宿主也较低，托盘登记可能被拒；请从普通本地目录启动，并核实实际宿主的令牌。");
                else Console.WriteLine("  本次诊断进程不低于任务栏；这不能证明其他宿主实例可以登记图标。");
            }
            catch (Exception ex) { Console.WriteLine("托盘令牌查询未完成，不能判断权限差异：" + ex.Message); }
        }
    }
    internal static class MaintenanceTools
    {
        private static int? ReadRdpGroupPolicy()
        {
            using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services"))
            {
                object value = key == null ? null : key.GetValue("fDenyTSConnections");
                return value == null ? (int?)null : Convert.ToInt32(value);
            }
        }
        private static int RunEnvironmentDiagnostics(bool? repairFailed = null)
        {
            NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
            IntPtr output = NativeMethods.GetStdHandle(-11);
            bool allocated = (output == IntPtr.Zero || output == new IntPtr(-1)) && NativeMethods.AllocConsole();
            NativeMethods.SetConsoleOutputCP(65001);
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
            try { Console.Title = "MaaEnd 桌面分身 - 系统环境与兼容性检测"; } catch { }

            Console.WriteLine();
            Console.WriteLine("======================================================");
            Console.WriteLine("       MaaEnd 桌面分身 - 系统环境与兼容性检测        ");
            Console.WriteLine("======================================================");
            Console.WriteLine();

            int failCount = 0;

            // 2. 管理员权限检查
            bool isAdmin = false;
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                WindowsPrincipal principal = new WindowsPrincipal(identity);
                isAdmin = principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            bool? listening = null;
            Console.Write("[1/7] 本机 RDP-Tcp 监听器 ... ");
            try
            {
                bool visible = NativeMethods.IsRdpListening();
                // 普通用户可能只能枚举自己的会话，看不到监听器不等于不存在。
                if (visible || isAdmin) listening = visible;
                Console.WriteLine(visible ? "OK (Listen)" : isAdmin ? "FAIL (未监听)" : "WARN (未看到监听器；可用管理员权限复核)");
            }
            catch (Exception ex) { Console.WriteLine("WARN (查询失败：" + ex.Message + ")"); }
            if (listening == false || (!listening.HasValue && repairFailed.HasValue)) failCount++;

            Console.Write("[2/7] 管理员提权状态 ... ");
            if (isAdmin)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("OK (已提权)");
                Console.ResetColor();
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("WARN (未提权)");
                Console.ResetColor();
                Console.WriteLine("      提示：启动分身或修改策略需要管理员权限，运行 bat 时会自动触发 UAC 提权。");
            }

            if (!repairFailed.HasValue) TrayDiagnostics.Print();

            if (listening != true || repairFailed.HasValue)
            {
                // 3. 远程桌面核心服务配置 (TermService)
                Console.Write("[3/7] 远程桌面核心服务 (TermService) ... ");
                try
                {
                    using (var service = new System.ServiceProcess.ServiceController("TermService"))
                    {
                        var status = service.Status;
                        var start = service.StartType;
                        bool running = status == System.ServiceProcess.ServiceControllerStatus.Running;
                        bool onDemand = !repairFailed.HasValue && start == System.ServiceProcess.ServiceStartMode.Manual && status == System.ServiceProcess.ServiceControllerStatus.Stopped;
                        bool ready = start != System.ServiceProcess.ServiceStartMode.Disabled && (running || onDemand);
                        Console.WriteLine((onDemand ? "INFO (可按需启动)" : ready ? "OK" : "FAIL") + " (" + status + ", " + start + ")");
                        if (!ready) failCount++;
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("FAIL (无法读取服务状态: " + ex.Message + ")");
                    failCount++;
                }

                // 4. 系统远程桌面连接策略 (fDenyTSConnections)
                Console.Write("[4/7] 本地 RDP 监听策略 (fDenyTSConnections) ... ");
                int denyTS = -1;
                int? policyValue = null;
                try
                {
                    using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Terminal Server"))
                    {
                        if (key != null)
                        {
                            denyTS = Convert.ToInt32(key.GetValue("fDenyTSConnections", 1));
                        }
                    }
                    policyValue = ReadRdpGroupPolicy();
                    denyTS = policyValue ?? denyTS;
                }
                catch { denyTS = -1; }
                if (denyTS == 0)
                {
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine("OK (已开启)");
                    Console.ResetColor();
                }
                else
                {
                    failCount++;
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine("FAIL (未开启或无法读取: " + denyTS + ")");
                    Console.ResetColor();
                    Console.WriteLine(policyValue.HasValue ? "      组策略禁止远程桌面，请联系策略管理员；本地修复不会覆盖它。" : denyTS == -1 ? "      请先核对读取配置的权限。" : "      可在维护工具菜单选择 2 开启本地监听。");
                }
                if (listening == false)
                {
                    string edition = Convert.ToString(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "EditionID", ""));
                    if (edition.StartsWith("Core", StringComparison.OrdinalIgnoreCase) || edition.IndexOf("Home", StringComparison.OrdinalIgnoreCase) >= 0)
                        Console.WriteLine("      版本线索：" + edition + " 通常不提供 RDP 主机。如果服务和策略都已开启但仍无监听，再核实定制系统是否带有服务端组件；不要仅凭版本号升级。");
                }
            }
            else Console.WriteLine("[3–4/7] 已确认 RDP 正在监听，跳过服务与策略排查。");

            // 5. Windows 原生 Child Session 状态探测 (只读)
            Console.Write("[5/7] 原生 Child Session 状态 (WTSIsChildSessionsEnabled) ... ");
            bool childApiOk = false;
            bool isEnabled = false;
            int lastErr = 0;
            try
            {
                childApiOk = NativeMethods.WTSIsChildSessionsEnabled(out isEnabled);
                if (!childApiOk) lastErr = Marshal.GetLastWin32Error();
            }
            catch (Exception ex)
            {
                lastErr = Marshal.GetHRForException(ex);
            }
            if (childApiOk)
            {
                bool required = repairFailed.HasValue && !isEnabled;
                if (required) failCount++;
                Console.ForegroundColor = required ? ConsoleColor.Red : isEnabled ? ConsoleColor.Green : ConsoleColor.Yellow;
                Console.WriteLine(isEnabled ? "OK (已启用)" : required ? "FAIL (修复后仍未启用)" : "INFO (支持但未启用，连接时将尝试启用)");
                Console.ResetColor();
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("FAIL (Win32错误码: " + lastErr + ")");
                Console.ResetColor();
                if (lastErr == 5)
                {
                    Console.WriteLine("      原因：拒绝访问 (Access Denied)，请以管理员身份运行。");
                }
                else if (lastErr == 120)
                {
                    Console.WriteLine("      原因：系统未实现该 API (ERROR_CALL_NOT_IMPLEMENTED)，可能是精简版 Windows。");
                }
                failCount++;
            }

            // 6. 本地免密凭据检查 (session_cred.dat)
            Console.Write("[6/7] 本地免密凭据 (session_cred.dat) ... ");
            try
            {
                Console.WriteLine(CredentialStore.LoadPassword() == null
                    ? "INFO (未配置；可在维护工具菜单选择 3 保存)" : "OK (已配置，DPAPI 解密通过)");
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL (无法读取或解密，请在维护工具菜单选择 3 重新保存)：" + ex.Message);
                failCount++;
            }

            Console.Write("[7/7] 后台宿主文件信任区域 ... ");
            string hostDir = AppDomain.CurrentDomain.BaseDirectory;
            string host = Path.Combine(hostDir, "maaend后台.exe");
            if (!File.Exists(host)) host = Path.Combine(hostDir, "MaaEnd-ChildSession.exe");
            bool hostFound = File.Exists(host);
            if (!hostFound) Console.WriteLine("未检测：同目录没有找到后台宿主，请完整解压后重试。");
            else
            {
                System.Security.SecurityZone zone = System.Security.Policy.Zone.CreateFromUrl(host).SecurityZone;
                Console.WriteLine(zone + " (" + host + ")");
                if (zone == System.Security.SecurityZone.Internet || zone == System.Security.SecurityZone.Untrusted)
                {
                    Console.WriteLine("      FAIL：宿主被判为不受信任区域，可能导致发布者警告及 Child Session 连接白屏。");
                    Console.WriteLine("      请检查文件的下载标记和目录完整性标签；确认来源后，在正常本地目录中解压运行。");
                    failCount++;
                }
            }
            Console.WriteLine();
            Console.WriteLine("======================================================");
            if (repairFailed == true) Console.WriteLine("【修复结果】配置步骤失败，请检查上方错误。");
            if (failCount == 0 && !listening.HasValue)
                Console.WriteLine("【检测结果】配置未见阻碍，但未能确认 RDP 监听状态；请用管理员权限复核。 ");
            else if (failCount == 0 && !hostFound)
                Console.WriteLine("【检测结果】已检查的配置未见阻碍，后台宿主文件未检测。");
            else if (failCount == 0)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("【检测结果】已检查的必需条件均已通过。");
                Console.ResetColor();
                Console.WriteLine("使用方式：双击宿主自动查找 MaaEnd，或将 MaaEnd.exe 或快捷方式拖到宿主 EXE 上。");
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("【检测结果】发现 " + failCount + " 项阻碍条件，请参照上方提示修复后再试。");
                Console.ResetColor();
            }
            Console.WriteLine("======================================================");
            Console.WriteLine();

            if (allocated)
            {
                Console.WriteLine("按任意键退出...");
                try { Console.ReadKey(); } catch { }
            }
            if (repairFailed == true || failCount != 0) return 1;
            return listening.HasValue && hostFound ? 0 : 2;
        }
        private enum ToolCommand { None, Check, FixRdp, SetupCred }
        private const string ElevationActionArg = "--elevated-action=2";
        private static void OpenMenuConsole(out bool allocated)
        {
            NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
            IntPtr output = NativeMethods.GetStdHandle(-11);
            allocated = (output == IntPtr.Zero || output == new IntPtr(-1)) && NativeMethods.AllocConsole();
            NativeMethods.SetConsoleOutputCP(65001);
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
            try { Console.Title = "MaaEnd 桌面分身 - 维护工具"; } catch { }
        }
        private static void WaitForExitKey()
        {
            Console.WriteLine();
            Console.WriteLine("按任意键退出...");
            try { Console.ReadKey(); } catch { }
        }
        private static ToolCommand ShowMenu()
        {
            while (true)
            {
                Console.WriteLine();
                Console.WriteLine("======================================================");
                Console.WriteLine("        MaaEnd 桌面分身 - 维护工具");
                Console.WriteLine("======================================================");
                Console.WriteLine("  1. 环境检测（只读）");
                Console.WriteLine("  2. 一键开启 RDP（需要管理员权限）");
                Console.WriteLine("  3. 一键免密（保存当前账户密码）");
                Console.WriteLine("  0. 退出");
                Console.Write("请选择 [0-3]: ");
                string input = Console.ReadLine();
                if (input == null) return ToolCommand.None;
                switch (input.Trim())
                {
                    case "0": return ToolCommand.None;
                    case "1": return ToolCommand.Check;
                    case "2": return ToolCommand.FixRdp;
                    case "3": return ToolCommand.SetupCred;
                    default: Console.WriteLine("无效选择，请输入 0-3。"); break;
                }
            }
        }
        private static int RunFixRdp()
        {
            NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
            Console.WriteLine("======================================================");
            Console.WriteLine("           正在一键配置并修复本地 RDP 环境");
            Console.WriteLine("======================================================");
            bool repairFailed = false;
            try
            {
                if (ReadRdpGroupPolicy().GetValueOrDefault() != 0)
                    throw new InvalidOperationException("组策略禁止远程桌面，未更改本机配置。请联系策略管理员。");
                Console.Write("[1/3] 配置远程桌面核心服务 (TermService) ... ");
                using (var service = new System.ServiceProcess.ServiceController("TermService"))
                {
                    var timeout = TimeSpan.FromSeconds(15);
                    if (service.StartType == System.ServiceProcess.ServiceStartMode.Disabled)
                    {
                        var config = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), "config TermService start= demand") { UseShellExecute = false, CreateNoWindow = true };
                        using (var proc = System.Diagnostics.Process.Start(config))
                        {
                            if (!proc.WaitForExit((int)timeout.TotalMilliseconds)) throw new TimeoutException("更改服务启动类型超时");
                            if (proc.ExitCode != 0) throw new System.ComponentModel.Win32Exception(proc.ExitCode);
                        }
                    }
                    if (service.Status == System.ServiceProcess.ServiceControllerStatus.StopPending)
                        service.WaitForStatus(System.ServiceProcess.ServiceControllerStatus.Stopped, timeout);
                    if (service.Status == System.ServiceProcess.ServiceControllerStatus.Stopped) service.Start();
                    else if (service.Status == System.ServiceProcess.ServiceControllerStatus.Paused) service.Continue();
                    service.WaitForStatus(System.ServiceProcess.ServiceControllerStatus.Running, timeout);
                }
                Console.WriteLine("OK (Running)");

                Console.Write("[2/3] 开启本地 RDP 监听策略 (fDenyTSConnections) ... ");
                using (var rdpKey = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\Terminal Server"))
                {
                    rdpKey.SetValue("fDenyTSConnections", 0, Microsoft.Win32.RegistryValueKind.DWord);
                }
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("OK");
                Console.ResetColor();

                Console.Write("[3/3] 激活内核 Child Session API ... ");
                if (!NativeMethods.WTSEnableChildSessions(true)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                Console.WriteLine("已提交启用请求");
            }
            catch (Exception ex)
            {
                repairFailed = true;
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("FAIL (" + ex.Message + ")");
                Console.ResetColor();
            }

            Console.WriteLine();
            Console.WriteLine("修复配置执行完成，正在运行环境检测...");
            Console.WriteLine();
            return RunEnvironmentDiagnostics(repairFailed);
        }
        private static int RunSetupCred()
        {
            NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string pwd;
            using (var dlg = new PasswordDialog(saveOnly: true))
            {
                if (dlg.ShowDialog() != DialogResult.OK || string.IsNullOrEmpty(dlg.EnteredPassword))
                {
                    Console.WriteLine("[MaaEnd-Tools] Cancelled by user.");
                    return 1;
                }
                pwd = dlg.EnteredPassword;
            }
            try
            {
                CredentialStore.SavePassword(pwd);
                Console.WriteLine("[MaaEnd-Tools] SUCCESS: 登录凭据已保存。");
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("[MaaEnd-Tools] ERROR: " + ex.Message);
                return 1;
            }
        }
        [STAThread]
        public static void Main(string[] args)
        {
            string callerSid = Startup.TakeCallerSid(ref args);
            bool menu = callerSid == null;
            bool menuConsole = false;
            ToolCommand command;
            if (menu)
            {
                if (args.Length != 0)
                {
                    Startup.EntryError("请直接双击本程序，按菜单选择操作。", 2);
                    return;
                }
                OpenMenuConsole(out menuConsole);
                command = ShowMenu();
                if (command == ToolCommand.None) return;
                args = command == ToolCommand.FixRdp ? new[] { ElevationActionArg } : new string[0];
            }
            else
            {
                if (args.Length != 1 || args[0] != ElevationActionArg)
                {
                    Startup.EntryError("不支持的提权请求。", 1);
                    return;
                }
                command = ToolCommand.FixRdp;
            }
            try
            {
                if (!Startup.CanRun(args, callerSid, command == ToolCommand.FixRdp)) return;
                switch (command)
                {
                    case ToolCommand.Check:
                        Environment.ExitCode = RunEnvironmentDiagnostics();
                        break;
                    case ToolCommand.FixRdp:
                        Environment.ExitCode = RunFixRdp();
                        break;
                    case ToolCommand.SetupCred:
                        Environment.ExitCode = RunSetupCred();
                        break;
                }
            }
            finally
            {
                if (menu && menuConsole) WaitForExitKey();
            }
        }
    }
}
