using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
namespace MaaChildHost
{
    internal static class NativeMethods
    {
        public const uint NoChildSessionId = uint.MaxValue;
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
        public static extern bool WTSEnableChildSessions([MarshalAs(UnmanagedType.Bool)] bool enable);
        [DllImport("wtsapi32.dll", SetLastError = true)]
        public static extern bool WTSIsChildSessionsEnabled([MarshalAs(UnmanagedType.Bool)] out bool enabled);
        [DllImport("wtsapi32.dll", SetLastError = true)]
        public static extern bool WTSGetChildSessionId(out uint sessionId);
        [DllImport("wtsapi32.dll", SetLastError = true)]
        public static extern bool WTSLogoffSession(IntPtr serverHandle, uint sessionId, [MarshalAs(UnmanagedType.Bool)] bool wait);
        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll")]
        public static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);
        public static uint GetCurrentSessionId()
        {
            uint sid;
            if (!ProcessIdToSessionId(GetCurrentProcessId(), out sid)) return 0;
            return sid;
        }
        public static uint? TryGetChildSessionId()
        {
            uint sid;
            if (!WTSGetChildSessionId(out sid)) return null;
            if (sid == NoChildSessionId || sid == GetCurrentSessionId()) return null;
            return sid;
        }
        [DllImport("kernel32.dll")]
        public static extern bool AttachConsole(int dwProcessId);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool AllocConsole();
        public const int ATTACH_PARENT_PROCESS = -1;
        [DllImport("kernel32.dll")]
        public static extern IntPtr GetStdHandle(int handle);
        [DllImport("kernel32.dll")]
        public static extern bool SetConsoleOutputCP(uint codePage);
    }
    internal static class CredentialStore
    {
        private static string GetCredFilePath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "session_cred.dat");
        }
        public static void SavePassword(string password)
        {
            byte[] plainBytes = Encoding.UTF8.GetBytes(password);
            byte[] cipherBytes = ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(GetCredFilePath(), cipherBytes);
        }
        public static string LoadPassword()
        {
            string filePath = GetCredFilePath();
            if (!File.Exists(filePath)) return null;
            try
            {
                byte[] cipherBytes = File.ReadAllBytes(filePath);
                byte[] plainBytes = ProtectedData.Unprotect(cipherBytes, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plainBytes);
            }
            catch
            {
                return null;
            }
        }
        public static void ClearPassword()
        {
            File.Delete(GetCredFilePath());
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
        [DispId(15)] void OnConfirmClose([Out] out bool allowClose);
        [DispId(16)] void OnReceivedTSPublicKey([In, MarshalAs(UnmanagedType.BStr)] string publicKey, [Out] out bool continueLogon);
        [DispId(17)] void OnAutoReconnecting([In] int disconnectReason, [In] int attemptCount, [Out] out int continueStatus);
        [DispId(18)] void OnAuthenticationWarningDisplayed();
        [DispId(19)] void OnAuthenticationWarningDismissed();
        [DispId(20)] void OnRemoteProgramResult([In, MarshalAs(UnmanagedType.BStr)] string remoteProgram, [In] int error, [In] bool isExecutable);
        [DispId(21)] void OnRemoteProgramDisplayed([In] bool displayed, [In] uint displayInformation);
        [DispId(29)] void OnRemoteWindowDisplayed([In] bool displayed, [In] ref IntPtr windowHandle, [In] int windowAttribute);
        [DispId(22)] void OnLogonError([In] int errorCode);
        [DispId(23)] void OnFocusReleased([In] int direction);
        [DispId(24)] void OnUserNameAcquired([In, MarshalAs(UnmanagedType.BStr)] string userName);
        [DispId(26)] void OnMouseInputModeChanged([In] bool isRelativeMouseMode);
        [DispId(28)] void OnServiceMessageReceived([In, MarshalAs(UnmanagedType.BStr)] string serviceMessage);
        [DispId(30)] void OnConnectionBarPullDown();
        [DispId(32)] void OnNetworkStatusChanged([In] uint qualityLevel, [In] int bandwidth, [In] int roundTripTime);
        [DispId(35)] void OnDevicesButtonPressed();
        [DispId(33)] void OnAutoReconnected();
        [DispId(34)] void OnAutoReconnecting2([In] int disconnectReason, [In] bool networkAvailable, [In] int attemptCount, [In] int maxAttemptCount);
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
            if (!IsHandleCreated) { IntPtr h = Handle; }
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
            // 原生密码注入：直接将本地密码送入非脚本化客户端接口，彻底免除外部安全中心弹窗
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
            public void OnRemoteWindowDisplayed(bool d, ref IntPtr h, int a) {}
            public void OnLogonError(int err) {}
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
        public static void Launch(uint sessionId, string exePath, string args, string workingDir)
        {
            Type schedulerType = Type.GetTypeFromProgID("Schedule.Service");
            if (schedulerType == null) throw new InvalidOperationException("未找到任务计划程序 COM 服务");
            object schedulerObj = Activator.CreateInstance(schedulerType);
            dynamic scheduler = schedulerObj;
            scheduler.Connect();
            dynamic rootFolder = scheduler.GetFolder("\\");
            dynamic taskDef = scheduler.NewTask(0);
            string taskName = "MaaEnd-ChildLaunch-" + Guid.NewGuid().ToString("N");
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
            dynamic action = taskDef.Actions.Create(0);
            action.Path = exePath;
            action.Arguments = args;
            action.WorkingDirectory = string.IsNullOrEmpty(workingDir) ? Path.GetDirectoryName(exePath) : workingDir;
            dynamic registeredTask = rootFolder.RegisterTaskDefinition(
                taskName, taskDef, 2, accountName, null, 3, null);
            try
            {
                registeredTask.RunEx(null, 0x4, (int)sessionId, null);
            }
            finally
            {
                try { rootFolder.DeleteTask(taskName, 0); } catch { }
                Marshal.ReleaseComObject(registeredTask);
                Marshal.ReleaseComObject(action);
                Marshal.ReleaseComObject(taskDef);
                Marshal.ReleaseComObject(rootFolder);
                Marshal.ReleaseComObject(schedulerObj);
            }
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
        private EventWaitHandle _showWaitHandle;
        private Thread _showListenerThread;
        private bool _launchMaaEndOnConnect = false;

        private string _customMaaEndPath = null;

        public MainForm(bool launchMaaEndOnConnect = false, string customMaaEndPath = null)
        {
            _launchMaaEndOnConnect = launchMaaEndOnConnect;
            _customMaaEndPath = customMaaEndPath;
        
            Text = "MaaEnd 桌面分身 (Windows 原生 Child Session)";
            ClientSize = new Size(1600, 940);
            StartPosition = FormStartPosition.CenterScreen;
            Panel topPanel = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Color.FromArgb(245, 245, 247) };
            _lblStatus = new Label { Text = "正在初始化桌面分身...", AutoSize = true, Location = new Point(12, 12), Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold) };
            _btnHide = new Button { Text = "隐藏至托盘", Location = new Point(340, 7), Width = 85, Height = 26 };
            _btnLogoff = new Button { Text = "注销分身", Location = new Point(430, 7), Width = 75, Height = 26 };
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
                    string resolved = ResolveMaaEndPath(files[0]);
                    if (File.Exists(resolved))
                    {
                        _customMaaEndPath = resolved;
                        LaunchMaaEnd();
                    }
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
            _btnHide.Click += delegate(object s, EventArgs e) { HideToTray(); };
            _btnLogoff.Click += delegate(object s, EventArgs e) { DoLogoffAndExit(); };
            _rdpControl.Connected += delegate(object s, EventArgs e) { UpdateStatus("物理通道已连通，正在进入分身桌面..."); };
            _rdpControl.LoginComplete += delegate(object s, EventArgs e) { OnLoginComplete(); };
            _rdpControl.Disconnected += delegate(object s, int reason) { OnConnectionLost("连接已断开 (代码: " + reason + ")"); };
            _rdpControl.FatalError += delegate(object s, int err) { OnConnectionLost("发生致命错误: " + err); };
            _showWaitHandle = new EventWaitHandle(false, EventResetMode.AutoReset, "MaaEndChildSessionHost_ShowEvent");
            _showListenerThread = new Thread(delegate()
            {
                while (!_explicitExit)
                {
                    try
                    {
                        if (_showWaitHandle.WaitOne())
                        {
                            if (_explicitExit) break;
                            Invoke(new Action(RestoreAndShow));
                        }
                    }
                    catch { break; }
                }
            }) { IsBackground = true };
            _showListenerThread.Start();
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            EnsureTrayIcon();
            StartConnection(CredentialStore.LoadPassword());
        }
        private void StartConnection(string password)
        {
            NativeMethods.WTSEnableChildSessions(true);
            UpdateStatus("正在连接原生 Child Session (1600x900)...");
            try
            {
                _rdpControl.ConnectChild(1600, 900, password);
            }
            catch (Exception ex)
            {
                UpdateStatus("连接失败: " + ex.Message);
            }
        }
        private void OnLoginComplete()
        {
            if (InvokeRequired) { Invoke(new Action(OnLoginComplete)); return; }
            ThreadPool.QueueUserWorkItem(delegate
            {
                uint? sid = null;
                for (int i = 0; i < 10; i++)
                {
                    sid = NativeMethods.TryGetChildSessionId();
                    if (sid.HasValue) break;
                    Thread.Sleep(200);
                }
                Invoke(new Action(delegate
                {
                    if (sid.HasValue)
                    {
                        _childSessionId = sid.Value;
                        _managedSessionId = sid.Value;
                        UpdateStatus("桌面分身运行中 (Child Session ID: " + sid.Value + ")");
                        if (_launchMaaEndOnConnect)
                        {
                            _launchMaaEndOnConnect = false;
                            LaunchMaaEnd();
                        }
                    }
                    else
                    {
                        UpdateStatus("已完成登录，等待受管会话同步...");
                    }
                }));
            });
        }
        private void OnConnectionLost(string reasonMsg)
        {
            if (InvokeRequired) { Invoke(new Action<string>(OnConnectionLost), reasonMsg); return; }
            _childSessionId = null;
            UpdateStatus(reasonMsg);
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
            uint? actualSid = NativeMethods.TryGetChildSessionId();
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
                string selected = null;
                dialog.Shown += async delegate {
                    try
                    {
                        string[] found = await System.Threading.Tasks.Task.Run(() => MaaEndDiscovery.Find(token), token);
                        if (token.IsCancellationRequested) return;
                        if (found.Length == 1 && string.Equals(found[0], Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MaaEnd.exe"), StringComparison.OrdinalIgnoreCase))
                        {
                            selected = found[0];
                            dialog.DialogResult = DialogResult.OK;
                            return;
                        }
                        choices.Items.AddRange(found);
                        info.Text = found.Length == 0 ? "未找到 MaaEnd.exe。请检查是否已解压，或把程序拖到宿主 EXE 上启动。" : "请确认要在桌面分身中以最高权限打开的 MaaEnd 路径：";
                        if (found.Length > 0) { choices.SelectedIndex = 0; open.Enabled = true; }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { if (!token.IsCancellationRequested) info.Text = "搜索失败：" + ex.Message; }
                };
                return dialog.ShowDialog() == DialogResult.OK ? selected ?? (string)choices.SelectedItem : null;
            }
        }
        public static string ResolveMaaEndPath(string customPath)
        {
            if (customPath == null) return ChooseMaaEndPath();
            customPath = customPath.Trim('"');
            if (customPath.Length != 0)
            {
                if (customPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(customPath))
                {
                    try
                    {
                        Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                        if (shellType != null)
                        {
                            dynamic shell = Activator.CreateInstance(shellType);
                            dynamic sc = shell.CreateShortcut(customPath);
                            string targetPath = sc.TargetPath;
                            if (File.Exists(targetPath) && string.Equals(Path.GetExtension(targetPath), ".exe", StringComparison.OrdinalIgnoreCase)) return Path.GetFullPath(targetPath);
                        }
                    }
                    catch { }
                }
                if (File.Exists(customPath) && string.Equals(Path.GetExtension(customPath), ".exe", StringComparison.OrdinalIgnoreCase)) return Path.GetFullPath(customPath);
                if (Directory.Exists(customPath))
                {
                    string cand = Path.Combine(customPath, "MaaEnd.exe");
                    if (File.Exists(cand)) return Path.GetFullPath(cand);
                }
            }
            return null;
        }

        private void LaunchMaaEnd()
        {
            uint? targetSid = VerifyTargetSession();
            if (!targetSid.HasValue)
            {
                MessageBox.Show("桌面分身会话未就绪或已失效，操作已终止。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string exe = ResolveMaaEndPath(_customMaaEndPath);
            if (exe == null && _customMaaEndPath == null) return;
            if (!File.Exists(exe))
            {
                MessageBox.Show("未找到 MaaEnd: " + _customMaaEndPath + "\r\n\r\n提示：您可以直接将 MaaEnd.exe 或其快捷方式拖拽到启动脚本上运行。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _customMaaEndPath = exe;
            if (VerifyTargetSession() != targetSid) return;
            try
            {
                ChildLauncher.Launch(targetSid.Value, exe, "", Path.GetDirectoryName(exe));
                UpdateStatus("已向 Child Session " + targetSid.Value + " 提交 MaaEnd 启动请求");
            }
            catch (Exception ex)
            {
                MessageBox.Show("提交启动失败: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public static string ResolveGamePath()
        {
            string[] candidates = new string[]
            {
                @"D:\Program Files (x86)\Hypergryph Launcher\Launcher.exe",
                @"C:\Program Files (x86)\Hypergryph Launcher\Launcher.exe",
                @"D:\Program Files\Hypergryph Launcher\Launcher.exe",
                @"C:\Program Files\Hypergryph Launcher\Launcher.exe",
                @"D:\Program Files (x86)\Hypergryph Launcher\games\Endfield Game\Endfield.exe",
                @"C:\Program Files (x86)\Hypergryph Launcher\games\Endfield Game\Endfield.exe",
                @"D:\Program Files\Hypergryph Launcher\games\Endfield Game\Endfield.exe",
                @"C:\Program Files\Hypergryph Launcher\games\Endfield Game\Endfield.exe"
            };
            foreach (string p in candidates)
            {
                if (File.Exists(p)) return p;
            }
            return null;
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
            if (Visible)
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
            _explicitExit = true;
            uint? activeChildId = NativeMethods.TryGetChildSessionId();
            uint currentHostSessionId = NativeMethods.GetCurrentSessionId();
            uint? targetSid = _childSessionId.HasValue ? _childSessionId : _managedSessionId;
            if (activeChildId.HasValue && targetSid.HasValue && activeChildId.Value == targetSid.Value)
            {
                if (activeChildId.Value != currentHostSessionId && activeChildId.Value != NativeMethods.NoChildSessionId)
                {
                    bool logoffOk = NativeMethods.WTSLogoffSession(IntPtr.Zero, activeChildId.Value, false);
                    Console.WriteLine("[ChildSessionHost] Logoff child session " + activeChildId.Value + " result: " + logoffOk);
                }
            }
            _childSessionId = null;
            _managedSessionId = null;
            try { if (_showWaitHandle != null) _showWaitHandle.Set(); } catch { }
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
                try
                {
                    using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Terminal Server"))
                    {
                        if (key != null)
                        {
                            denyTS = Convert.ToInt32(key.GetValue("fDenyTSConnections", 1));
                        }
                    }
                    using (var policy = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services"))
                    {
                        if (policy != null) denyTS = Convert.ToInt32(policy.GetValue("fDenyTSConnections", denyTS));
                    }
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
                    Console.WriteLine("      解决：运行【一键开启RDP.bat】即可自动开启该策略。");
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
            string pwd = CredentialStore.LoadPassword();
            if (!string.IsNullOrEmpty(pwd))
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("OK (已配置，DPAPI 解密通过)");
                Console.ResetColor();
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("INFO (未配置)");
                Console.ResetColor();
                Console.WriteLine("      说明：尚未保存凭据。若当前账户有登录密码，首次建议运行【一键免密.bat】。");
            }

            Console.Write("[7/7] 程序文件信任区域 ... ");
            System.Security.SecurityZone zone = System.Security.Policy.Zone.CreateFromUrl(Application.ExecutablePath).SecurityZone;
            Console.WriteLine(zone);
            if (zone == System.Security.SecurityZone.Internet || zone == System.Security.SecurityZone.Untrusted)
            {
                Console.WriteLine("      FAIL：程序被判为不受信任区域，可能导致发布者警告及 Child Session 连接白屏。");
                Console.WriteLine("      请检查文件的下载标记和目录完整性标签；确认来源后，在正常本地目录中解压运行。");
                failCount++;
            }
            Console.WriteLine();
            Console.WriteLine("======================================================");
            if (repairFailed == true) Console.WriteLine("【修复结果】配置步骤失败，请检查上方错误。");
            if (failCount == 0 && !listening.HasValue)
                Console.WriteLine("【检测结果】配置未见阻碍，但未能确认 RDP 监听状态；请用管理员权限复核。 ");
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
            return listening.HasValue ? 0 : 2;
        }
        private static bool ShowExistingHost()
        {
            EventWaitHandle handle;
            if (!EventWaitHandle.TryOpenExisting("MaaEndChildSessionHost_ShowEvent", System.Security.AccessControl.EventWaitHandleRights.Modify, out handle)) return false;
            using (handle) return handle.Set();
        }
        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length > 0 && (args[0].Equals("--check", StringComparison.OrdinalIgnoreCase) || args[0].Equals("-c", StringComparison.OrdinalIgnoreCase)))
            {
                Environment.ExitCode = RunEnvironmentDiagnostics();
                return;
            }
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                WindowsPrincipal principal = new WindowsPrincipal(identity);
                if (!principal.IsInRole(WindowsBuiltInRole.Administrator))
                {
                    StringBuilder sbArgs = new StringBuilder();
                    if (args != null && args.Length > 0)
                    {
                        foreach (string a in args)
                        {
                            if (sbArgs.Length > 0) sbArgs.Append(" ");
                            if (a.Length == 0 || a.Contains(" ") || a.Contains("\t") || a.Contains("\""))
                            {
                                sbArgs.Append('"').Append(System.Text.RegularExpressions.Regex.Replace(a, @"(\\*)""", "$1$1\\\""));
                                sbArgs.Append('\\', a.Length - a.TrimEnd('\\').Length).Append('"');
                            }
                            else sbArgs.Append(a);
                        }
                    }

                    System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath)
                    {
                        UseShellExecute = true,
                        Verb = "runas",
                        Arguments = sbArgs.ToString()
                    };
                    try
                    {
                        var proc = System.Diagnostics.Process.Start(psi);
                        if (proc != null && args != null && args.Length > 0)
                        {
                            proc.WaitForExit();
                            Environment.Exit(proc.ExitCode);
                            return;
                        }
                    }
                    catch (System.ComponentModel.Win32Exception ex)
                    {
                        NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
                        Console.Error.WriteLine("无法取得管理员权限：" + ex.Message);
                        Environment.ExitCode = 1;
                    }
                    return;
                }
            }
            if (args != null && args.Length > 0)
            {
                string cmd = args[0].ToLowerInvariant();
                if (cmd == "--fix-rdp" || cmd == "-f")
                {
                    NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
                    Console.WriteLine("======================================================");
                    Console.WriteLine("           正在一键配置并修复本地 RDP 环境");
                    Console.WriteLine("======================================================");
                    bool repairFailed = false;
                    try
                    {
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
                        using (var tsKey = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services"))
                        {
                            tsKey.SetValue("fPromptForPassword", 0, Microsoft.Win32.RegistryValueKind.DWord);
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
                    Environment.ExitCode = RunEnvironmentDiagnostics(repairFailed);
                    return;
                }
                if (cmd == "--setup-cred" || cmd == "-s")
                {
                    NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
                    string pwd = null;
                    if (Console.IsInputRedirected)
                    {
                        pwd = Console.ReadLine();
                    }
                    if (string.IsNullOrEmpty(pwd))
                    {
                        Application.EnableVisualStyles();
                        Application.SetCompatibleTextRenderingDefault(false);
                        using (var dlg = new PasswordDialog(saveOnly: true))
                        {
                            if (dlg.ShowDialog() == DialogResult.OK && !string.IsNullOrEmpty(dlg.EnteredPassword))
                            {
                                pwd = dlg.EnteredPassword;
                            }
                            else
                            {
                                Console.WriteLine("[ChildSessionHost] Cancelled by user.");
                                Environment.Exit(1);
                                return;
                            }
                        }
                    }
                    try
                    {
                        CredentialStore.SavePassword(pwd);
                        Console.WriteLine("[ChildSessionHost] SUCCESS: 登录凭据已保存。");
                        Environment.Exit(0);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("[ChildSessionHost] ERROR: " + ex.Message);
                        Environment.Exit(1);
                    }
                    return;
                }
                else if (cmd == "--status")
                {
                    NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
                    uint? sid = NativeMethods.TryGetChildSessionId();
                    if (sid.HasValue)
                    {
                        Console.WriteLine("RUNNING:" + sid.Value);
                    }
                    else
                    {
                        Console.WriteLine("STOPPED");
                    }
                    Environment.Exit(0);
                    return;
                }
                else if (cmd == "--show")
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
                else if (cmd == "--logoff")
                {
                    NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
                    uint? activeChildId = NativeMethods.TryGetChildSessionId();
                    uint currentHostSessionId = NativeMethods.GetCurrentSessionId();
                    if (activeChildId.HasValue && activeChildId.Value != currentHostSessionId && activeChildId.Value != NativeMethods.NoChildSessionId)
                    {
                        bool ok = NativeMethods.WTSLogoffSession(IntPtr.Zero, activeChildId.Value, false);
                        Console.WriteLine("[ChildSessionHost] Logoff session " + activeChildId.Value + ": " + ok);
                    }
                    else
                    {
                        Console.WriteLine("[ChildSessionHost] No child session to logoff.");
                    }
                    Environment.Exit(0);
                    return;
                }
                else if (cmd == "--launch-maaend")
                {
                    NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
                    uint? activeChildId = NativeMethods.TryGetChildSessionId();
                    if (!activeChildId.HasValue)
                    {
                        Console.Error.WriteLine("[ChildSessionHost] Child session is not running.");
                        Environment.Exit(1);
                        return;
                    }
                    string customPath = args.Length > 1 ? args[1] : null;
                    string exe = MainForm.ResolveMaaEndPath(customPath);
                    if (NativeMethods.TryGetChildSessionId() != activeChildId || !File.Exists(exe))
                    {
                        Console.Error.WriteLine(!File.Exists(exe) ? "没有可启动的 MaaEnd：" + customPath : "目标子会话已改变，操作已取消。");
                        Environment.Exit(1);
                        return;
                    }
                    ChildLauncher.Launch(activeChildId.Value, exe, "", Path.GetDirectoryName(exe));
                    Console.WriteLine("[ChildSessionHost] Launched MaaEnd into session " + activeChildId.Value + ": " + exe);
                    Environment.Exit(0);
                    return;
                }
                else if (cmd == "--launch-game")
                {
                    NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
                    uint? activeChildId = NativeMethods.TryGetChildSessionId();
                    if (!activeChildId.HasValue)
                    {
                        Console.Error.WriteLine("[ChildSessionHost] Child session is not running.");
                        Environment.Exit(1);
                        return;
                    }
                    string target = MainForm.ResolveGamePath();
                    if (target == null)
                    {
                        Console.Error.WriteLine("[ChildSessionHost] Game launcher executable not found.");
                        Environment.Exit(1);
                        return;
                    }
                    ChildLauncher.Launch(activeChildId.Value, target, "", Path.GetDirectoryName(target));
                    Console.WriteLine("[ChildSessionHost] Launched game into session " + activeChildId.Value + ": " + target);
                    Environment.Exit(0);
                    return;
                }
            }
            string customMaaEnd = null;
            bool autoLaunchMaaEnd = args.Length == 0;

            if (args != null && args.Length > 0)
            {
                string cmd = args[0].ToLowerInvariant();
                string first = args[0].Trim('"');

                if (cmd == "--start")
                {
                    autoLaunchMaaEnd = true;
                    if (args.Length > 1) customMaaEnd = args[1].Trim('"');
                }
                else if (cmd == "--no-auto-launch")
                {
                    autoLaunchMaaEnd = false;
                }
                else if (!first.StartsWith("-", StringComparison.Ordinal) || File.Exists(first) || Directory.Exists(first))
                {
                    customMaaEnd = first;
                    autoLaunchMaaEnd = true;
                }
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "MaaEndChildSessionHost_SingleInstanceMutex", out createdNew))
            {
                if (!createdNew)
                {
                    uint? activeChildId = NativeMethods.TryGetChildSessionId();
                    if (args.Length != 0 && activeChildId.HasValue && autoLaunchMaaEnd)
                    {
                        string exe = MainForm.ResolveMaaEndPath(customMaaEnd);
                        if (NativeMethods.TryGetChildSessionId() == activeChildId && File.Exists(exe))
                        {
                            try { ChildLauncher.Launch(activeChildId.Value, exe, "", Path.GetDirectoryName(exe)); }
                            catch (Exception ex) { MessageBox.Show("提交启动失败：" + ex.Message); Environment.ExitCode = 1; }
                        }
                        else if (customMaaEnd != null && !File.Exists(exe))
                        {
                            MessageBox.Show("找不到指定的 MaaEnd：" + customMaaEnd);
                            Environment.ExitCode = 1;
                        }
                    }

                    try
                    {
                        ShowExistingHost();
                    }
                    catch { }
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (autoLaunchMaaEnd)
                {
                    string resolved = MainForm.ResolveMaaEndPath(customMaaEnd);
                    if (resolved == null)
                    {
                        if (customMaaEnd != null) MessageBox.Show("找不到指定的 MaaEnd：" + customMaaEnd);
                        Environment.ExitCode = 1;
                        return;
                    }
                    customMaaEnd = resolved;
                }
                Application.Run(new MainForm(autoLaunchMaaEnd, customMaaEnd));
            }
        }
    }
}
