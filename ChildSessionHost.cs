using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
namespace MaaChildHost
{
    internal static partial class NativeMethods
    {
        public const uint NoChildSessionId = uint.MaxValue;
        [DllImport("wtsapi32.dll", SetLastError = true)]
        public static extern bool WTSGetChildSessionId(out uint sessionId);
        [DllImport("wtsapi32.dll", SetLastError = true)]
        public static extern bool WTSLogoffSession(IntPtr serverHandle, uint sessionId, [MarshalAs(UnmanagedType.Bool)] bool wait);
        private static System.ComponentModel.Win32Exception LastError(string operation)
        {
            int code = Marshal.GetLastWin32Error();
            return new System.ComponentModel.Win32Exception(code, operation + " (Win32 " + code + "): " + new System.ComponentModel.Win32Exception(code).Message);
        }
        public static uint? GetChildSessionId()
        {
            uint sid, host;
            if (!WTSGetChildSessionId(out sid))
            {
                // ERROR_NOT_FOUND：本机实测无子会话时返回 FALSE/1168，不能当成查询失败。
                if (Marshal.GetLastWin32Error() == 1168) return null;
                throw LastError("查询子会话失败");
            }
            if (sid == NoChildSessionId) return null;
            if (!ProcessIdToSessionId(GetCurrentProcessId(), out host)) throw LastError("查询宿主会话失败");
            if (sid == host) throw new InvalidOperationException("目标是宿主会话，操作已拒绝。");
            return sid;
        }
        public static void EnableChildSessions()
        {
            if (!WTSEnableChildSessions(true)) throw LastError("启用 Child Session 失败");
        }
        public static void RequestLogoff(uint expected)
        {
            if (GetChildSessionId() != expected) throw new InvalidOperationException("目标子会话已改变，未提交注销。");
            if (!WTSLogoffSession(IntPtr.Zero, expected, false)) throw LastError("提交注销失败");
        }
    }
    [ComImport]
    [Guid("302D8188-0052-4807-806A-362B628F9AC5")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMsRdpExtendedSettings
    {
        void set_Property(
            [In, MarshalAs(UnmanagedType.BStr)] string propertyName,
            [In, MarshalAs(UnmanagedType.Struct)] ref object value);
        [return: MarshalAs(UnmanagedType.Struct)]
        object get_Property([In, MarshalAs(UnmanagedType.BStr)] string propertyName);
    }
    [ComImport]
    [Guid("2F079C4C-87B2-4AFD-97AB-20CDB43038AE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMsRdpClientNonScriptable
    {
        void put_ClearTextPassword([In, MarshalAs(UnmanagedType.BStr)] string value);
        void put_PortablePassword([In, MarshalAs(UnmanagedType.BStr)] string value);
        [return: MarshalAs(UnmanagedType.BStr)] string get_PortablePassword();
        void put_PortableSalt([In, MarshalAs(UnmanagedType.BStr)] string value);
        [return: MarshalAs(UnmanagedType.BStr)] string get_PortableSalt();
        void put_BinaryPassword([In, MarshalAs(UnmanagedType.BStr)] string value);
        [return: MarshalAs(UnmanagedType.BStr)] string get_BinaryPassword();
        void put_BinarySalt([In, MarshalAs(UnmanagedType.BStr)] string value);
        [return: MarshalAs(UnmanagedType.BStr)] string get_BinarySalt();
        void ResetPassword();
    }
    [ComImport]
    [Guid("336D5562-EFA8-482E-8CB3-C5C0FC7A7DB6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    [TypeLibType(TypeLibTypeFlags.FDispatchable)]
    internal interface IMsTscAxEvents
    {
        [DispId(1)] void OnConnecting();
        [DispId(2)] void OnConnected();
        [DispId(3)] void OnLoginComplete();
        [DispId(4)] void OnDisconnected([In] int disconnectReason);
        [DispId(5)] void OnEnterFullScreenMode();
        [DispId(6)] void OnLeaveFullScreenMode();
        [DispId(7)] void OnChannelReceivedData([In, MarshalAs(UnmanagedType.BStr)] string channelName, [In, MarshalAs(UnmanagedType.BStr)] string data);
        [DispId(8)] void OnRequestGoFullScreen();
        [DispId(9)] void OnRequestLeaveFullScreen();
        [DispId(10)] void OnFatalError([In] int errorCode);
        [DispId(11)] void OnWarning([In] int warningCode);
        [DispId(12)] void OnRemoteDesktopSizeChange([In] int width, [In] int height);
        [DispId(13)] void OnIdleTimeoutNotification();
        [DispId(14)] void OnRequestContainerMinimize();
        [DispId(15)] void OnConfirmClose([Out, MarshalAs(UnmanagedType.VariantBool)] out bool allowClose);
        [DispId(16)] void OnReceivedTSPublicKey([In, MarshalAs(UnmanagedType.BStr)] string publicKey, [Out, MarshalAs(UnmanagedType.VariantBool)] out bool continueLogon);
        [DispId(17)] void OnAutoReconnecting([In] int disconnectReason, [In] int attemptCount, [Out] out int continueStatus);
        [DispId(18)] void OnAuthenticationWarningDisplayed();
        [DispId(19)] void OnAuthenticationWarningDismissed();
        [DispId(20)] void OnRemoteProgramResult([In, MarshalAs(UnmanagedType.BStr)] string remoteProgram, [In] int error, [In, MarshalAs(UnmanagedType.VariantBool)] bool isExecutable);
        [DispId(21)] void OnRemoteProgramDisplayed([In, MarshalAs(UnmanagedType.VariantBool)] bool displayed, [In] uint displayInformation);
        [DispId(29)] void OnRemoteWindowDisplayed([In, MarshalAs(UnmanagedType.VariantBool)] bool displayed, [In] IntPtr windowHandle, [In] int windowAttribute);
        [DispId(22)] void OnLogonError([In] int errorCode);
        [DispId(23)] void OnFocusReleased([In] int direction);
        [DispId(24)] void OnUserNameAcquired([In, MarshalAs(UnmanagedType.BStr)] string userName);
        [DispId(26)] void OnMouseInputModeChanged([In, MarshalAs(UnmanagedType.VariantBool)] bool isRelativeMouseMode);
        [DispId(28)] void OnServiceMessageReceived([In, MarshalAs(UnmanagedType.BStr)] string serviceMessage);
        [DispId(30)] void OnConnectionBarPullDown();
        [DispId(32)] void OnNetworkStatusChanged([In] uint qualityLevel, [In] int bandwidth, [In] int roundTripTime);
        [DispId(35)] void OnDevicesButtonPressed();
        [DispId(33)] void OnAutoReconnected();
        [DispId(34)] void OnAutoReconnecting2([In] int disconnectReason, [In, MarshalAs(UnmanagedType.VariantBool)] bool networkAvailable, [In] int attemptCount, [In] int maxAttemptCount);
    }
    internal sealed class RdpActiveXControl : AxHost
    {
        private const string RdpClientClsid = "A0C63C30-F08D-4AB4-907C-34905D770C7D";
        private ConnectionPointCookie _eventCookie;
        private RdpEventSink _eventSink;
        public event EventHandler Connected;
        public event EventHandler LoginComplete;
        public event EventHandler<int> Disconnected;
        public event EventHandler<int> FatalError;
        public event EventHandler<int> LogonNotification;
        public RdpActiveXControl() : base(RdpClientClsid)
        {
            Dock = DockStyle.Fill;
        }
        protected override void CreateSink()
        {
            base.CreateSink();
            _eventSink = new RdpEventSink(this);
            _eventCookie = new ConnectionPointCookie(GetOcx(), _eventSink, typeof(IMsTscAxEvents));
        }
        protected override void DetachSink()
        {
            try
            {
                if (_eventCookie != null)
                {
                    _eventCookie.Disconnect();
                    _eventCookie = null;
                }
                _eventSink = null;
            }
            finally
            {
                base.DetachSink();
            }
        }
        public void ConnectChild(int width, int height, string password)
        {
            if (!IsHandleCreated) CreateControl();
            object ocx = GetOcx();
            if (ocx == null) throw new InvalidOperationException("RDP OCX not ready");
            SetComProp(ocx, "Server", "127.0.0.2");
            SetComProp(ocx, "UserName", Environment.UserName);
            SetComProp(ocx, "Domain", ".");
            SetComProp(ocx, "DesktopWidth", width);
            SetComProp(ocx, "DesktopHeight", height);
            SetComProp(ocx, "ColorDepth", 32);
            object adv = GetComProp(ocx, "AdvancedSettings7");
            SetComProp(adv, "RDPPort", 3389);
            SetComProp(adv, "EnableCredSspSupport", true);
            SetComProp(adv, "SmartSizing", false);
            SetComProp(adv, "EnableWindowsKey", 1);
            SetComProp(adv, "RedirectClipboard", false);
            SetComProp(adv, "RedirectDrives", false);
            SetComProp(adv, "RedirectPrinters", false);
            SetComProp(adv, "RedirectPorts", false);
            SetComProp(adv, "RedirectSmartCards", false);
            object secured = GetComProp(ocx, "SecuredSettings2");
            if (secured != null)
            {
                SetComProp(secured, "KeyboardHookMode", 1);
                SetComProp(secured, "AudioRedirectionMode", 2);
            }
            // 通过非脚本化接口把明文密码交给控件，由 RDP 加密通道发送；用户名和域需与登录身份一致才会自动登录。
            if (!string.IsNullOrEmpty(password))
            {
                IMsRdpClientNonScriptable nonScriptable = ocx as IMsRdpClientNonScriptable;
                if (nonScriptable != null)
                {
                    nonScriptable.put_ClearTextPassword(password);
                }
            }
            IMsRdpExtendedSettings extendedSettings = (IMsRdpExtendedSettings)ocx;
            object val = true;
            extendedSettings.set_Property("ConnectToChildSession", ref val);
            ocx.GetType().InvokeMember("Connect", BindingFlags.InvokeMethod, null, ocx, null, CultureInfo.InvariantCulture);
        }
        private static void SetComProp(object target, string name, object val)
        {
            target.GetType().InvokeMember(name, BindingFlags.SetProperty, null, target, new object[] { val }, CultureInfo.InvariantCulture);
        }
        private static object GetComProp(object target, string name)
        {
            return target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, null, CultureInfo.InvariantCulture);
        }
        [ComVisible(true)]
        [ClassInterface(ClassInterfaceType.None)]
        private sealed class RdpEventSink : IMsTscAxEvents
        {
            private readonly RdpActiveXControl _owner;
            public RdpEventSink(RdpActiveXControl owner) { _owner = owner; }
            public void OnConnecting() {}
            public void OnConnected() { if (_owner.Connected != null) _owner.Connected(_owner, EventArgs.Empty); }
            public void OnLoginComplete() { if (_owner.LoginComplete != null) _owner.LoginComplete(_owner, EventArgs.Empty); }
            public void OnDisconnected(int reason) { if (_owner.Disconnected != null) _owner.Disconnected(_owner, reason); }
            public void OnEnterFullScreenMode() {}
            public void OnLeaveFullScreenMode() {}
            public void OnChannelReceivedData(string c, string d) {}
            public void OnRequestGoFullScreen() {}
            public void OnRequestLeaveFullScreen() {}
            public void OnFatalError(int err) { if (_owner.FatalError != null) _owner.FatalError(_owner, err); }
            public void OnWarning(int w) {}
            public void OnRemoteDesktopSizeChange(int w, int h) {}
            public void OnIdleTimeoutNotification() {}
            public void OnRequestContainerMinimize() {}
            public void OnConfirmClose(out bool allowClose) { allowClose = true; }
            public void OnReceivedTSPublicKey(string k, out bool c) { c = true; }
            public void OnAutoReconnecting(int r, int a, out int s) { s = 0; }
            public void OnAuthenticationWarningDisplayed() {}
            public void OnAuthenticationWarningDismissed() {}
            public void OnRemoteProgramResult(string p, int e, bool x) {}
            public void OnRemoteProgramDisplayed(bool d, uint i) {}
            public void OnRemoteWindowDisplayed(bool d, IntPtr h, int a) {}
            public void OnLogonError(int err) { if (_owner.LogonNotification != null) _owner.LogonNotification(_owner, err); }
            public void OnFocusReleased(int d) {}
            public void OnUserNameAcquired(string u) {}
            public void OnMouseInputModeChanged(bool m) {}
            public void OnServiceMessageReceived(string m) {}
            public void OnConnectionBarPullDown() {}
            public void OnNetworkStatusChanged(uint q, int b, int r) {}
            public void OnDevicesButtonPressed() {}
            public void OnAutoReconnected() { if (_owner.LoginComplete != null) _owner.LoginComplete(_owner, EventArgs.Empty); }
            public void OnAutoReconnecting2(int r, bool n, int a, int m) {}
        }
    }
    internal static class ChildLauncher
    {
        internal static System.Diagnostics.ProcessStartInfo ReadShortcut(string path)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            try
            {
                dynamic link = shell.CreateShortcut(Path.GetFullPath(path));
                try
                {
                    string exe = link.TargetPath;
                    if (!File.Exists(exe) || !string.Equals(Path.GetExtension(exe), ".exe", StringComparison.OrdinalIgnoreCase))
                        throw new FileNotFoundException("快捷方式未指向存在的 EXE。", exe);
                    return new System.Diagnostics.ProcessStartInfo(exe, (string)link.Arguments) { WorkingDirectory = (string)link.WorkingDirectory };
                }
                finally { Marshal.ReleaseComObject(link); }
            }
            finally { Marshal.ReleaseComObject(shell); }
        }
        public static string Launch(uint sessionId, System.Diagnostics.ProcessStartInfo target)
        {
            Type schedulerType = Type.GetTypeFromProgID("Schedule.Service");
            if (schedulerType == null) throw new InvalidOperationException("未找到任务计划程序 COM 服务");
            object schedulerObj = Activator.CreateInstance(schedulerType);
            dynamic scheduler = schedulerObj;
            dynamic rootFolder = null, taskDef = null, action = null, registeredTask = null;
            string taskName = "MaaEnd-ChildLaunch-" + Guid.NewGuid().ToString("N");
            string cleanupWarning = null;
            try
            {
                scheduler.Connect();
                rootFolder = scheduler.GetFolder("\\");
                taskDef = scheduler.NewTask(0);
                string accountName = WindowsIdentity.GetCurrent().Name;
                taskDef.RegistrationInfo.Author = "MaaEnd";
                taskDef.Settings.Enabled = true;
                taskDef.Settings.Hidden = true;
                taskDef.Settings.AllowDemandStart = true;
                taskDef.Settings.ExecutionTimeLimit = "PT0S";
                taskDef.Settings.DisallowStartIfOnBatteries = false;
                taskDef.Settings.StopIfGoingOnBatteries = false;
                taskDef.Principal.UserId = accountName;
                taskDef.Principal.LogonType = 3;
                taskDef.Principal.RunLevel = 1;
                action = taskDef.Actions.Create(0);
                action.Path = target.FileName;
                action.Arguments = target.Arguments;
                action.WorkingDirectory = string.IsNullOrEmpty(target.WorkingDirectory) ? Path.GetDirectoryName(target.FileName) : target.WorkingDirectory;
                registeredTask = rootFolder.RegisterTaskDefinition(
                    taskName, taskDef, 2, accountName, null, 3, null);
                if (NativeMethods.GetChildSessionId() != sessionId) throw new InvalidOperationException("目标子会话已改变，未提交启动请求。");
                registeredTask.RunEx(null, 0x4, (int)sessionId, null);
            }
            finally
            {
                if (registeredTask != null)
                {
                    try { rootFolder.DeleteTask(taskName, 0); }
                    catch (Exception ex) { cleanupWarning = "临时计划任务 " + taskName + " 未能清除：" + ex.Message; }
                    Marshal.ReleaseComObject(registeredTask);
                }
                if (action != null) Marshal.ReleaseComObject(action);
                if (taskDef != null) Marshal.ReleaseComObject(taskDef);
                if (rootFolder != null) Marshal.ReleaseComObject(rootFolder);
                Marshal.ReleaseComObject(schedulerObj);
            }
            return cleanupWarning;
        }
    }
    public class MainForm : Form
    {
        private readonly RdpActiveXControl _rdpControl;
        private readonly System.Windows.Forms.Timer _trayRetry = new System.Windows.Forms.Timer { Interval = 3000 };
        private readonly TrayWindow _trayWindow;
        private sealed class TrayWindow : NativeWindow, IDisposable
        {
            private readonly MainForm _owner;
            public TrayWindow(MainForm owner)
            {
                _owner = owner;
                // 使用独立、不可见的顶层窗口接收任务栏广播，不依赖 RDP 窗口是否可见。
                CreateHandle(new CreateParams { Caption = "MaaEnd.Tray" });
                ChangeWindowMessageFilterEx(Handle, TaskbarCreated, 1, IntPtr.Zero);
                ChangeWindowMessageFilterEx(Handle, TrayMessage, 1, IntPtr.Zero);
            }
            protected override void WndProc(ref Message m)
            {
                if (!_owner._explicitExit && m.Msg == TrayMessage && m.WParam.ToInt64() == 1)
                {
                    if (m.LParam.ToInt64() == 0x203) _owner.ToggleVisibility(); // WM_LBUTTONDBLCLK
                    else if (m.LParam.ToInt64() == 0x205) _owner._trayMenu.Show(Cursor.Position); // WM_RBUTTONUP
                }
                else if (TaskbarCreated != 0 && m.Msg == TaskbarCreated && !_owner._explicitExit)
                    _owner._trayRetry.Start();
                base.WndProc(ref m);
            }
            public void Dispose() { DestroyHandle(); }
        }
        private const int TrayMessage = 0x8001;
        private static readonly uint TaskbarCreated = RegisterWindowMessage("TaskbarCreated");
        private readonly ContextMenuStrip _trayMenu = new ContextMenuStrip();
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct TrayData
        {
            public int Size;
            public IntPtr Window;
            public uint Id, Flags, Callback;
            public IntPtr IconHandle;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
            public uint State, StateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
            public uint InfoFlags;
            public Guid Guid;
            public IntPtr BalloonIcon;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern bool Shell_NotifyIcon(uint operation, ref TrayData data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")]
        private static extern bool ChangeWindowMessageFilterEx(IntPtr window, uint message, uint action, IntPtr changeInfo);
        private bool UpdateTray(uint operation)
        {
            var data = new TrayData { Size = Marshal.SizeOf(typeof(TrayData)), Window = _trayWindow.Handle, Id = 1,
                Flags = 7, Callback = TrayMessage, IconHandle = Icon.Handle, Tip = "MaaEnd 桌面分身（双击恢复）" };
            return Shell_NotifyIcon(operation, ref data);
        }
        private void EnsureTrayIcon()
        {
            _trayRetry.Enabled = !(UpdateTray(1 /* NIM_MODIFY */) || UpdateTray(0 /* NIM_ADD */));
        }
        private readonly Label _lblStatus;
        private readonly Button _btnHide;
        private readonly Button _btnLogoff;
        private uint? _childSessionId;
        private uint? _managedSessionId;
        private bool _explicitExit = false;
        private bool _launchMaaEndOnConnect = false;
        private System.Diagnostics.ProcessStartInfo _customTarget = null;
        private string _password;
        private bool _canReconnect;

        public MainForm(bool launchMaaEndOnConnect = false, System.Diagnostics.ProcessStartInfo customTarget = null)
        {
            _launchMaaEndOnConnect = launchMaaEndOnConnect;
            _customTarget = customTarget;
        
            Text = "MaaEnd 桌面分身 (Windows 原生 Child Session)";
            ClientSize = new Size(1600, 940);
            StartPosition = FormStartPosition.CenterScreen;
            Panel topPanel = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Color.FromArgb(245, 245, 247) };
            const int reservedWidth = 200;
            _lblStatus = new Label { Text = "正在初始化桌面分身...", AutoSize = false, Location = new Point(12, 3), Size = new Size(ClientSize.Width - reservedWidth, 34), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold) };
            _btnHide = new Button { Text = "隐藏至托盘", Location = new Point(ClientSize.Width - 180, 7), Anchor = AnchorStyles.Top | AnchorStyles.Right, Width = 85, Height = 26 };
            _btnLogoff = new Button { Text = "注销分身", Location = new Point(ClientSize.Width - 87, 7), Anchor = AnchorStyles.Top | AnchorStyles.Right, Width = 75, Height = 26 };
            topPanel.Controls.Add(_lblStatus);
            topPanel.Controls.Add(_btnHide);
            topPanel.Controls.Add(_btnLogoff);
            Controls.Add(topPanel);
            Panel rdpContainer = new Panel { Dock = DockStyle.Fill };
            _rdpControl = new RdpActiveXControl();
            rdpContainer.Controls.Add(_rdpControl);
            Controls.Add(rdpContainer);
            rdpContainer.BringToFront();
            AllowDrop = true;
            topPanel.AllowDrop = true;
            rdpContainer.AllowDrop = true;
            DragEventHandler onDragEnter = delegate(object s, DragEventArgs e) {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
            };
            DragEventHandler onDragDrop = delegate(object s, DragEventArgs e) {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files != null && files.Length > 0)
                {
                    System.Diagnostics.ProcessStartInfo target = ResolveMaaEndTarget(files[0]);
                    if (target != null) LaunchMaaEnd(target);
                    else MessageBox.Show("找不到指定的 MaaEnd：" + files[0]);
                }
            };
            DragEnter += onDragEnter;
            DragDrop += onDragDrop;
            topPanel.DragEnter += onDragEnter;
            topPanel.DragDrop += onDragDrop;
            rdpContainer.DragEnter += onDragEnter;
            rdpContainer.DragDrop += onDragDrop;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            _trayWindow = new TrayWindow(this);
            _trayRetry.Tick += delegate { EnsureTrayIcon(); };
            _trayMenu.Items.Add("显示/隐藏 桌面分身", null, delegate { ToggleVisibility(); });
            _trayMenu.Items.Add("注销分身并退出", null, delegate { DoLogoffAndExit(); });
            _trayMenu.Items.Add("仅退出宿主（不注销分身）", null, delegate { ExitHost(); });
            _btnHide.Click += delegate(object s, EventArgs e) { HideToTray(); };
            _btnLogoff.Click += delegate(object s, EventArgs e) { DoLogoffAndExit(); };
            _rdpControl.Connected += delegate(object s, EventArgs e) { UpdateStatus("物理通道已连通，正在进入分身桌面..."); };
            _rdpControl.LoginComplete += delegate(object s, EventArgs e) { OnLoginComplete(); };
            _rdpControl.LogonNotification += delegate(object s, int code) {
                string reason;
                switch (code)
                {
                    case -6: case -1: reason = "权限不足"; break;
                    case 0: case unchecked((int)0xC000006D): reason = "登录凭据无效"; break;
                    case 1: case unchecked((int)0xC0000224): reason = "需要更新密码"; break;
                    case unchecked((int)0xC000006E): reason = "账户限制"; break;
                    case 2: reason = "登录或登录后处理失败"; break;
                    default: UpdateStatus("ActiveX 登录通知 (代码: " + code + ")"); return;
                }
                _logonProblem = "ActiveX 登录：" + reason + " (代码: " + code + ")";
                UpdateStatus(_logonProblem);
            };
            _lblStatus.Click += delegate {
                if (_canReconnect) StartConnection();
                else if (_canRetrySync) OnLoginComplete();
            };
            _rdpControl.Disconnected += delegate(object s, int reason) { OnConnectionLost("连接已断开 (代码: " + reason + ")"); };
            _rdpControl.FatalError += delegate(object s, int err) { OnConnectionLost("发生致命错误: " + err); };
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            EnsureTrayIcon();
            string password;
            try { password = CredentialStore.LoadPassword(); }
            catch (Exception ex)
            {
                MessageBox.Show("无法读取已保存的凭据，请双击 MaaEnd-Tools.exe 选择 3 重新保存后再启动。\r\n" + ex.Message, "凭据读取失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                _explicitExit = true;
                Close();
                return;
            }
            _password = password;
            StartConnection();
        }
        private void StartConnection()
        {
            _canReconnect = false;
            _canRetrySync = false;
            _syncGeneration++;
            _childSessionId = null;
            _connectionProblem = null;
            try
            {
                NativeMethods.EnableChildSessions();
                UpdateStatus("正在连接原生 Child Session (1600x900)...");
                _rdpControl.ConnectChild(1600, 900, _password);
            }
            catch (Exception ex)
            {
                _canReconnect = true;
                UpdateStatus("连接失败: " + ex.Message + "；点击状态文字重试连接。");
            }
        }
        private string _logonProblem;
        private string _connectionProblem;
        private int _syncGeneration;
        private bool _canRetrySync;
        private async void OnLoginComplete()
        {
            if (InvokeRequired) { Invoke(new Action(OnLoginComplete)); return; }
            _logonProblem = null;
            _connectionProblem = null;
            int generation = ++_syncGeneration;
            _canRetrySync = false;
            _canReconnect = false;
            _childSessionId = null;
            UpdateStatus("已登录，正在获取子会话 ID...");
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                while (generation == _syncGeneration && !_explicitExit && !IsDisposed)
                {
                    uint? sid = NativeMethods.GetChildSessionId();
                    if (sid.HasValue)
                    {
                        _childSessionId = _managedSessionId = sid;
                        UpdateStatus("桌面分身运行中 (Child Session ID: " + sid + ")");
                        if (_launchMaaEndOnConnect && !LaunchMaaEnd(_customTarget))
                        {
                            _canRetrySync = true;
                            UpdateStatus("自动启动未完成；点击状态文字重试。");
                        }
                        return;
                    }
                    if (elapsed.Elapsed >= TimeSpan.FromSeconds(15)) throw new TimeoutException("等待子会话 ID 超时");
                    await System.Threading.Tasks.Task.Delay(250);
                }
            }
            catch (Exception ex)
            {
                _canRetrySync = true;
                UpdateStatus(ex.Message + "；点击状态文字重试。");
            }
        }
        private void OnConnectionLost(string reasonMsg)
        {
            if (InvokeRequired) { Invoke(new Action<string>(OnConnectionLost), reasonMsg); return; }
            _syncGeneration++;
            _canRetrySync = false;
            _canReconnect = true;
            _childSessionId = null;
            if (_connectionProblem == null) _connectionProblem = reasonMsg;
            UpdateStatus((_logonProblem == null ? _connectionProblem : _logonProblem + "；" + _connectionProblem) + "；点击状态文字重新连接。");
        }
        private void UpdateStatus(string msg)
        {
            if (InvokeRequired) { Invoke(new Action<string>(UpdateStatus), msg); return; }
            _lblStatus.Text = msg;
            Console.WriteLine("[ChildSessionHost] " + msg);
        }
        private uint? VerifyTargetSession()
        {
            if (!_childSessionId.HasValue) return null;
            uint? actualSid;
            try { actualSid = NativeMethods.GetChildSessionId(); }
            catch (Exception ex) { UpdateStatus(ex.Message); return null; }
            if (!actualSid.HasValue || actualSid.Value != _childSessionId.Value)
            {
                _childSessionId = null;
                UpdateStatus("目标 Child Session 已失效或发生变更，操作已取消");
                return null;
            }
            return actualSid.Value;
        }
        // 自动发现只提出候选，不把未知来源的同名文件直接交给最高权限任务。
        internal static string ChooseMaaEndPath()
        {
            using (var dialog = new Form { Text = "查找 MaaEnd", Width = 780, Height = 300, StartPosition = FormStartPosition.CenterScreen })
            using (var cancel = new CancellationTokenSource())
            {
                var info = new Label { Dock = DockStyle.Top, Height = 42, Text = "正在查找 MaaEnd：先查安装记录，未命中时搜索本地固定磁盘。关闭此窗口可取消。" };
                var choices = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true };
                var open = new Button { Dock = DockStyle.Bottom, Text = "使用所选程序", Enabled = false, DialogResult = DialogResult.OK };
                dialog.Controls.Add(choices);
                dialog.Controls.Add(info);
                dialog.Controls.Add(open);
                dialog.FormClosing += delegate { cancel.Cancel(); };
                var token = cancel.Token;
                dialog.Shown += async delegate {
                    try
                    {
                        string[] found = await System.Threading.Tasks.Task.Run(() => MaaEndDiscovery.Find(token), token);
                        if (token.IsCancellationRequested) return;
                        choices.Items.AddRange(found);
                        info.Text = found.Length == 0 ? "未找到 MaaEnd.exe。请检查是否已解压，或把程序拖到宿主 EXE 上启动。" : "请确认要在桌面分身中以最高权限打开的 MaaEnd 路径：";
                        if (found.Length > 0) { choices.SelectedIndex = 0; open.Enabled = true; }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { if (!token.IsCancellationRequested) info.Text = "搜索失败：" + ex.Message; }
                };
                return dialog.ShowDialog() == DialogResult.OK ? (string)choices.SelectedItem : null;
            }
        }
        public static System.Diagnostics.ProcessStartInfo ResolveMaaEndTarget(string customPath)
        {
            if (customPath == null) customPath = ChooseMaaEndPath();
            if (customPath == null) return null;
            customPath = customPath.Trim('"');
            if (customPath.Length == 0) return null;
            if (customPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(customPath))
            {
                try { return ChildLauncher.ReadShortcut(customPath); }
                catch { return null; }
            }
            if (File.Exists(customPath) && string.Equals(Path.GetExtension(customPath), ".exe", StringComparison.OrdinalIgnoreCase))
                return new System.Diagnostics.ProcessStartInfo(Path.GetFullPath(customPath));
            return null;
        }

        private bool LaunchMaaEnd(System.Diagnostics.ProcessStartInfo target)
        {
            uint? targetSid = VerifyTargetSession();
            if (!targetSid.HasValue)
            {
                MessageBox.Show("桌面分身会话未就绪或已失效，操作已终止。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (!File.Exists(target.FileName))
            {
                MessageBox.Show("未找到 MaaEnd: " + target.FileName + "\r\n\r\n提示：您可以直接将 MaaEnd.exe 或其快捷方式拖拽到启动脚本上运行。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (VerifyTargetSession() != targetSid) return false;
            try
            {
                string cleanupWarning = ChildLauncher.Launch(targetSid.Value, target);
                _customTarget = target;
                _launchMaaEndOnConnect = false;
                UpdateStatus(cleanupWarning ?? "已向 Child Session " + targetSid.Value + " 提交 MaaEnd 启动请求");
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("提交启动失败: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        private void HideToTray()
        {
            Hide();
            EnsureTrayIcon();
        }
        public void RestoreAndShow()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
            TopMost = true;
            TopMost = false;
        }
        private void ToggleVisibility()
        {
            if (Visible && WindowState != FormWindowState.Minimized)
            {
                HideToTray();
            }
            else
            {
                RestoreAndShow();
            }
        }
        private void DoLogoffAndExit()
        {
            try
            {
                uint? active = NativeMethods.GetChildSessionId();
                if (active.HasValue)
                {
                    if (active != (_childSessionId ?? _managedSessionId)) throw new InvalidOperationException("无法确认此会话由本窗口管理，未提交注销。");
                    NativeMethods.RequestLogoff(active.Value);
                    UpdateStatus("已提交注销请求：" + active.Value);
                }
            }
            catch (Exception ex)
            {
                UpdateStatus(ex.Message);
                MessageBox.Show(this, ex.Message, "未能注销分身", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            ExitHost();
        }
        private void ExitHost()
        {
            _explicitExit = true;
            _childSessionId = null;
            _managedSessionId = null;
            Close();
            Application.Exit();
        }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _trayRetry.Dispose();
            UpdateTray(2 /* NIM_DELETE */);
            _trayWindow.Dispose();
            _trayMenu.Dispose();
            base.OnFormClosed(e);
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !_explicitExit)
            {
                e.Cancel = true;
                HideToTray();
            }
            else
            {
                base.OnFormClosing(e);
            }
        }
    }
    internal static class Program
    {
        private const string ShowEventName = "MaaEndChildSessionHost_ShowEvent";
        private static bool ValidArguments(string[] args)
        {
            if (args.Length == 0) return true;
            switch (args[0].ToLowerInvariant())
            {
                case "--start": case "--launch-maaend": return args.Length == 1 || (args.Length == 2 && !string.IsNullOrWhiteSpace(args[1]) && !args[1].StartsWith("-", StringComparison.Ordinal));
                case "--status": case "--show": case "--logoff": case "--no-auto-launch": return args.Length == 1;
                default: return args.Length == 1 && !string.IsNullOrWhiteSpace(args[0]) && !args[0].StartsWith("-", StringComparison.Ordinal) && !args[0].StartsWith("/", StringComparison.Ordinal);
            }
        }
        private static void RestoreCurrentWindow()
        {
            Form form = Form.ActiveForm;
            if (form == null && Application.OpenForms.Count != 0) form = Application.OpenForms[Application.OpenForms.Count - 1];
            if (form == null || form.IsDisposed) return;
            var host = form as MainForm;
            if (host != null) host.RestoreAndShow();
            else { if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal; form.Activate(); }
        }
        private static bool ShowExistingHost()
        {
            EventWaitHandle handle;
            if (!EventWaitHandle.TryOpenExisting(ShowEventName, System.Security.AccessControl.EventWaitHandleRights.Modify, out handle)) return false;
            using (handle) return handle.Set();
        }
        [STAThread]
        public static void Main(string[] args)
        {
            string callerSid = Startup.TakeCallerSid(ref args);
            if (!ValidArguments(args))
            {
                Startup.EntryError("参数无效。用法：宿主 [目标路径 | --start [路径] | --no-auto-launch | --status | --show | --logoff | --launch-maaend [路径]]", 2);
                return;
            }
            bool statusOnly = args.Length == 1 && string.Equals(args[0], "--status", StringComparison.OrdinalIgnoreCase);
            bool showOnly = args.Length == 1 && string.Equals(args[0], "--show", StringComparison.OrdinalIgnoreCase);
            // 已运行的宿主可直接恢复；只有事件句柄拒绝访问时才需要提权。
            if (args.Length == 0 || showOnly)
            {
                try { if (ShowExistingHost()) return; }
                catch (UnauthorizedAccessException) { }
            }
            if (!Startup.CanRun(args, callerSid, !statusOnly)) return;
            if (args != null && args.Length > 0)
            {
                string cmd = args[0].ToLowerInvariant();
                if (cmd == "--show")
                {
                    NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
                    try
                    {
                        if (ShowExistingHost()) return;
                        Console.Error.WriteLine("当前没有可恢复的分身窗口。");
                    }
                    catch (Exception ex) { Console.Error.WriteLine("无法显示分身窗口：" + ex.Message); }
                    Environment.ExitCode = 1;
                    return;
                }
                else if (cmd == "--status" || cmd == "--logoff" || cmd == "--launch-maaend")
                {
                    NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
                    try
                    {
                        uint? sid = NativeMethods.GetChildSessionId();
                        if (cmd == "--status") Console.WriteLine(sid.HasValue ? "RUNNING:" + sid.Value : "STOPPED");
                        else if (cmd == "--logoff")
                        {
                            if (!sid.HasValue) Console.WriteLine("当前没有可注销的子会话。");
                            else
                            {
                                NativeMethods.RequestLogoff(sid.Value);
                                Console.WriteLine("已提交注销请求：" + sid.Value);
                            }
                        }
                        else
                        {
                            if (!sid.HasValue) throw new InvalidOperationException("没有运行中的子会话。");
                            System.Diagnostics.ProcessStartInfo target = MainForm.ResolveMaaEndTarget(args.Length > 1 ? args[1] : null);
                            if (target == null || !File.Exists(target.FileName)) throw new InvalidOperationException("未找到或未选择启动目标。");
                            string cleanupWarning = ChildLauncher.Launch(sid.Value, target);
                            Console.WriteLine("已向子会话 " + sid.Value + " 提交启动请求：" + target.FileName);
                            if (cleanupWarning != null) Console.Error.WriteLine(cleanupWarning);
                        }
                    }
                    catch (Exception ex) { Console.Error.WriteLine(cmd + ": " + ex.Message); Environment.ExitCode = 1; }
                    return;
                }
            }
            string customMaaEnd = null;
            bool autoLaunchMaaEnd = args.Length == 0;
            System.Diagnostics.ProcessStartInfo customTarget = null;

            if (args != null && args.Length > 0)
            {
                string cmd = args[0].ToLowerInvariant();

                if (cmd == "--start")
                {
                    autoLaunchMaaEnd = true;
                    if (args.Length > 1) customMaaEnd = args[1].Trim('"');
                }
                else if (cmd == "--no-auto-launch")
                {
                    autoLaunchMaaEnd = false;
                }
                else
                {
                    customMaaEnd = args[0].Trim('"');
                    autoLaunchMaaEnd = true;
                }
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "MaaEndChildSessionHost_SingleInstanceMutex", out createdNew))
            {
                if (!createdNew)
                {
                    try
                    {
                        if (!ShowExistingHost()) Startup.EntryError("已有宿主，但恢复窗口的入口尚未就绪，请稍后重试。", 1);
                    }
                    catch (UnauthorizedAccessException ex) { Startup.EntryError("无法通知现有宿主：" + ex.Message, 1); }

                    if (args.Length != 0 && autoLaunchMaaEnd)
                    {
                        try
                        {
                            uint? sid = NativeMethods.GetChildSessionId();
                            if (!sid.HasValue) throw new InvalidOperationException("没有运行中的子会话。");
                            System.Diagnostics.ProcessStartInfo target = MainForm.ResolveMaaEndTarget(customMaaEnd);
                            if (target == null || !File.Exists(target.FileName)) throw new InvalidOperationException("未找到或未选择 MaaEnd：" + customMaaEnd);
                            string cleanupWarning = ChildLauncher.Launch(sid.Value, target);
                            if (cleanupWarning != null) MessageBox.Show(cleanupWarning, "启动已提交", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        catch (Exception ex) { MessageBox.Show("未能提交启动请求：" + ex.Message); Environment.ExitCode = 1; }
                    }
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
                using (var dispatcher = new WindowsFormsSynchronizationContext())
                using (var drained = new ManualResetEvent(false))
                {
                    // 选择器的模态消息循环和主窗口共享 UI 线程；在两者显示之前就可接收通知。
                    var listener = ThreadPool.RegisterWaitForSingleObject(show, delegate {
                        dispatcher.Post(delegate { RestoreCurrentWindow(); }, null);
                    }, null, Timeout.Infinite, false);
                    try
                    {
                        if (autoLaunchMaaEnd)
                        {
                            customTarget = MainForm.ResolveMaaEndTarget(customMaaEnd);
                            if (customTarget == null)
                            {
                                if (customMaaEnd != null) MessageBox.Show("找不到指定的 MaaEnd：" + customMaaEnd);
                                Environment.ExitCode = 1;
                                return;
                            }
                        }
                        Application.Run(new MainForm(autoLaunchMaaEnd, customTarget));
                    }
                    finally { if (listener.Unregister(drained)) drained.WaitOne(); }
                }
            }
        }
    }
}
