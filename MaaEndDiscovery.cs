using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MaaChildHost
{
    internal static class MaaEndDiscovery
    {
        private const string Exe = "MaaEnd.exe";
        private const uint EnumUsnData = 0x000900b3;

        [StructLayout(LayoutKind.Sequential)]
        private struct MftEnumData { public long Start, LowUsn, HighUsn; }
        // FILE_ID_DESCRIPTOR includes a 16-byte union, even for a 64-bit NTFS file ID.
        [StructLayout(LayoutKind.Sequential, Size = 24)]
        private struct FileId { public int Size, Type; public long Id; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle volume, uint code, ref MftEnumData input, int inputSize, [Out] byte[] buffer, int capacity, out int count, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern SafeFileHandle OpenFileById(SafeFileHandle volume, ref FileId id, uint access, FileShare share, IntPtr security, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, int capacity, uint flags);

        internal static string[] Find(CancellationToken token, out string warning)
        {
            token.ThrowIfCancellationRequested();
            warning = "";
            string adjacent = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Exe);
            if (File.Exists(adjacent)) return new[] { adjacent };

            var hits = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var errors = new List<string>();
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                token.ThrowIfCancellationRequested();
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                try
                {
                    if (drive.DriveFormat == "NTFS") ScanVolume(drive.Name, hits, token);
                }
                catch (Win32Exception ex) { errors.Add(drive.Name + " " + ex.Message); }
                catch (IOException ex) { errors.Add(drive.Name + " " + ex.Message); }
            }
            if (errors.Count != 0) warning = "部分磁盘未能完整搜索：" + string.Join("；", errors.ToArray());
            var result = new string[hits.Count];
            hits.CopyTo(result);
            return result;
        }

        private static void ScanVolume(string root, SortedSet<string> hits, CancellationToken token)
        {
            using (var volume = CreateFileW(@"\\.\" + root.TrimEnd('\\'), 0x80000000, FileShare.ReadWrite, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero))
            {
                if (volume.IsInvalid) throw new Win32Exception();
                var cursor = new MftEnumData { HighUsn = long.MaxValue };
                byte[] buffer = new byte[1 << 20];
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    int count;
                    if (!DeviceIoControl(volume, EnumUsnData, ref cursor, 24, buffer, buffer.Length, out count, IntPtr.Zero))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error == 38) return; // ERROR_HANDLE_EOF
                        throw new Win32Exception(error);
                    }
                    cursor.Start = BitConverter.ToInt64(buffer, 0);
                    for (int pos = 8; pos < count; )
                    {
                        int length = BitConverter.ToInt32(buffer, pos);
                        if (length < 60 || length > count - pos || BitConverter.ToUInt16(buffer, pos + 4) != 2)
                            throw new IOException("无法解析 NTFS 文件记录。");
                        var attrs = (FileAttributes)BitConverter.ToUInt32(buffer, pos + 52);
                        if ((attrs & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0 && BitConverter.ToUInt16(buffer, pos + 56) == Exe.Length * 2)
                        {
                            int offset = BitConverter.ToUInt16(buffer, pos + 58);
                            if (string.Equals(Encoding.Unicode.GetString(buffer, pos + offset, Exe.Length * 2), Exe, StringComparison.OrdinalIgnoreCase))
                                AddMatch(volume, BitConverter.ToInt64(buffer, pos + 16), hits);
                        }
                        pos += length;
                    }
                }
            }
        }

        private static void AddMatch(SafeFileHandle volume, long parent, SortedSet<string> hits)
        {
            var id = new FileId { Size = 24, Id = parent };
            using (var dir = OpenFileById(volume, ref id, 0, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, 0x02000000)) // FILE_FLAG_BACKUP_SEMANTICS
            {
                if (dir.IsInvalid) return;
                var path = new StringBuilder(32768);
                uint length = GetFinalPathNameByHandleW(dir, path, path.Capacity, 0);
                if (length == 0 || length >= path.Capacity) return;
                string directory = path.ToString();
                if (!directory.StartsWith(@"\\?\", StringComparison.Ordinal)) return;
                string candidate = Path.Combine(directory.Substring(4), Exe);
                if (File.Exists(candidate)) hits.Add(candidate);
            }
        }
    }
}
