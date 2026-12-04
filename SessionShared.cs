using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
namespace MaaChildHost
{
    internal static partial class NativeMethods
    {
        [DllImport("wtsapi32.dll", SetLastError = true)]
        public static extern bool WTSEnableChildSessions([MarshalAs(UnmanagedType.Bool)] bool enable);
        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);
        [DllImport("kernel32.dll")]
        public static extern bool AttachConsole(int dwProcessId);
        public const int ATTACH_PARENT_PROCESS = -1;
        [DllImport("kernel32.dll")]
        public static extern IntPtr GetStdHandle(int handle);
    }
    internal static partial class CredentialStore
    {
        private static string GetCredFilePath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MaaEndChildSession", "session_cred.dat");
        }
        public static string LoadPassword()
        {
            // 新位置按用户隔离；只读兼容旧版放在 EXE 旁的凭据。
            foreach (string path in new[] { GetCredFilePath(), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "session_cred.dat") })
            {
                byte[] bytes;
                try { bytes = File.ReadAllBytes(path); }
                catch (FileNotFoundException) { continue; }
                catch (DirectoryNotFoundException) { continue; }
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser));
            }
            return null;
        }
    }
    internal static class Startup
    {
        private const string ElevationPrefix = "--elevated-from=";
        internal static void EntryError(string message, int exitCode)
        {
            Environment.ExitCode = exitCode;
            NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
            IntPtr error = NativeMethods.GetStdHandle(-12);
            if (error == IntPtr.Zero || error == new IntPtr(-1)) MessageBox.Show(message, "桌面分身", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else Console.Error.WriteLine(message);
        }
        internal static string TakeCallerSid(ref string[] args)
        {
            if (args.Length == 0 || !args[0].StartsWith(ElevationPrefix, StringComparison.Ordinal)) return null;
            string sid = args[0].Substring(ElevationPrefix.Length);
            var original = new string[args.Length - 1];
            Array.Copy(args, 1, original, 0, original.Length);
            args = original;
            return sid;
        }
        internal static bool CanRun(string[] args, string callerSid, bool requireAdmin)
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                bool elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                if (callerSid != null && (!elevated || callerSid != identity.User.Value))
                {
                    EntryError("不支持切换账户提权。请用当前桌面账户确认 UAC；未读取或保存密码，也未创建分身。", 1);
                    return false;
                }
                if (!requireAdmin || elevated) return true;
                var command = new StringBuilder(ElevationPrefix).Append(identity.User.Value);
                foreach (string arg in args)
                {
                    command.Append(' ');
                    if (arg.Length == 0 || arg.IndexOfAny(new[] { ' ', '\t', '"' }) >= 0)
                    {
                        command.Append('"').Append(System.Text.RegularExpressions.Regex.Replace(arg, @"(\\*)""", "$1$1\\\""));
                        command.Append('\\', arg.Length - arg.TrimEnd('\\').Length).Append('"');
                    }
                    else command.Append(arg);
                }
                try
                {
                    var start = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath, command.ToString()) { UseShellExecute = true, Verb = "runas" };
                    using (var proc = System.Diagnostics.Process.Start(start))
                    {
                        if (args.Length > 0) { proc.WaitForExit(); Environment.ExitCode = proc.ExitCode; }
                    }
                }
                catch (System.ComponentModel.Win32Exception ex) { EntryError("无法取得管理员权限：" + ex.Message, 1); }
                return false;
            }
        }
    }
}
