using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Threading;
using Microsoft.Win32;

namespace MaaChildHost
{
    internal static class MaaEndDiscovery
    {
        private const string Exe = "MaaEnd.exe";
        private const string CurrentVersion = @"SOFTWARE\Microsoft\Windows\CurrentVersion\";

        internal static string[] Find() { return Find(CancellationToken.None); }

        internal static string[] Find(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var hits = new List<string>();
            string host = AppDomain.CurrentDomain.BaseDirectory;
            Probe(hits, host);
            if (hits.Count != 0) return hits.ToArray();
            Probe(hits, Path.Combine(host, "MaaEnd"));
            if (hits.Count != 0) return Unique(hits);
            foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                    SkipUnreadable(delegate { ReadRegistry(hits, hive, view, token); });

            foreach (string dir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetEnvironmentVariable("ProgramW6432") })
                if (!string.IsNullOrEmpty(dir)) Probe(hits, Path.Combine(dir, "MaaEnd"));
            Probe(hits, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\MaaEnd"));

            var roots = new List<string>();
            foreach (DriveInfo drive in DriveInfo.GetDrives())
                if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                {
                    roots.Add(drive.Name);
                    Probe(hits, Path.Combine(drive.Name, @"Program Files\MaaEnd"));
                    Probe(hits, Path.Combine(drive.Name, @"Program Files (x86)\MaaEnd"));
                }
            return hits.Count == 0 ? ScanRoots(roots.ToArray(), token) : Unique(hits);
        }

        private static void ReadRegistry(List<string> hits, RegistryHive hive, RegistryView view, CancellationToken token)
        {
            using (var root = RegistryKey.OpenBaseKey(hive, view))
            {
                SkipUnreadable(delegate {
                    using (var app = root.OpenSubKey(CurrentVersion + @"App Paths\" + Exe))
                        if (app != null) AddFile(hits, app.GetValue(null) as string);
                });
                using (var apps = root.OpenSubKey(CurrentVersion + "Uninstall"))
                {
                    if (apps == null) return;
                    foreach (string name in apps.GetSubKeyNames())
                        SkipUnreadable(delegate {
                            token.ThrowIfCancellationRequested();
                            using (var app = apps.OpenSubKey(name))
                            {
                                if (app == null) return;
                                string location = app.GetValue("InstallLocation") as string;
                                if (!string.IsNullOrWhiteSpace(location)) Probe(hits, location.Trim().Trim('"'));
                                string icon = app.GetValue("DisplayIcon") as string;
                                if (icon == null) return;
                                int comma = icon.LastIndexOf(',');
                                int index;
                                if (comma >= 0 && int.TryParse(icon.Substring(comma + 1), out index)) icon = icon.Substring(0, comma);
                                AddFile(hits, icon);
                            }
                        });
                }
            }
        }

        private static void Probe(List<string> hits, string directory)
        {
            AddFile(hits, Path.Combine(directory, Exe));
        }

        private static void AddFile(List<string> hits, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            path = path.Trim().Trim('"');
            if (path.Length < 3 || path[1] != ':' || (path[2] != '\\' && path[2] != '/')) return;
            if (string.Equals(Path.GetFileName(path), Exe, StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                hits.Add(Path.GetFullPath(path));
        }

        internal static string[] ScanRoots(string[] roots) { return ScanRoots(roots, CancellationToken.None); }

        internal static string[] ScanRoots(string[] roots, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var hits = new List<string>();
            foreach (string root in roots)
            {
                var pending = new Stack<string>();
                pending.Push(root);
                while (pending.Count != 0)
                {
                    token.ThrowIfCancellationRequested();
                    string dir = pending.Pop();
                    try
                    {
                        if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) continue;
                        string candidate = Path.Combine(dir, Exe);
                        if (File.Exists(candidate)) hits.Add(Path.GetFullPath(candidate));
                        foreach (string child in Directory.EnumerateDirectories(dir)) pending.Push(child);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    catch (SecurityException) { }
                }
            }
            return Unique(hits);
        }

        private static string[] Unique(List<string> hits)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            hits.RemoveAll(delegate(string path) { return !seen.Add(path); });
            return hits.ToArray();
        }

        private static void SkipUnreadable(Action read)
        {
            try { read(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            catch (ArgumentException) { } // Registry values are supplied by arbitrary installers.
            catch (NotSupportedException) { }
        }
    }
}
