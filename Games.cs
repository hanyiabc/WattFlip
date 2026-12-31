using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WattFlip
{
    static class Games
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ProcessEntry
        {
            public int Size, Usage, Pid;
            public IntPtr Heap;
            public int Module, Threads, Parent, Priority, Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(int flags, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snap, ref ProcessEntry e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr snap, ref ProcessEntry e);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        static HashSet<string> NewSet() => new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Exe names of all running processes. Reads names only, so it also sees elevated games.</summary>
        static HashSet<string> Running()
        {
            IntPtr snap = CreateToolhelp32Snapshot(2, 0);
            if (snap == new IntPtr(-1)) throw new Win32Exception();
            try
            {
                var names = NewSet();
                var e = new ProcessEntry { Size = Marshal.SizeOf<ProcessEntry>() };
                for (bool ok = Process32FirstW(snap, ref e); ok; ok = Process32NextW(snap, ref e)) names.Add(e.Name);
                return names;
            }
            finally { CloseHandle(snap); }
        }

        /// <summary>The running game that should trigger Performance, or null.</summary>
        public static string FindRunning(Config cfg)
        {
            var running = Running();
            string hit = cfg.PerformanceApps.FirstOrDefault(running.Contains);
            // The Steam registry value can be stale when Steam is closed.
            if (hit == null && cfg.SteamGames && running.Contains("steam.exe") &&
                Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "RunningAppID", 0) is int app &&
                app != 0 && !cfg.SteamIgnoreAppIds.Contains(app))
                hit = "Steam game " + app;
            return hit;
        }

        public static HashSet<string> FindInstalled(IEnumerable<string> folders)
        {
            var found = NewSet();
            AddWindowsGames(found);
            foreach (string f in folders)
                if (Directory.Exists(f)) AddFolder(new DirectoryInfo(f), found);
            return found;
        }

        /// <summary>Games that Windows Game Bar has recognised and that are still installed.</summary>
        static void AddWindowsGames(HashSet<string> found)
        {
            using (var root = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
            {
                if (root == null) return;
                foreach (string name in root.GetSubKeyNames())
                    using (var key = root.OpenSubKey(name))
                        if (key?.GetValue("MatchedExeFullPath") is string path && path.Length > 2 && path[1] == ':' && File.Exists(path))
                            found.Add(Path.GetFileName(path));
            }
        }

        /// <summary>Unity games have a "Name_Data" folder next to Name.exe; Unreal games live in Project\Binaries\Win64.</summary>
        static void AddFolder(DirectoryInfo dir, HashSet<string> found)
        {
            try
            {
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return;
                var subs = dir.GetDirectories();
                bool unreal = Is(dir, "Win64") && Is(dir.Parent, "Binaries") && !Is(dir.Parent.Parent, "Engine");
                foreach (var f in dir.GetFiles("*.exe"))
                    if (unreal || subs.Any(d => Is(d, Path.GetFileNameWithoutExtension(f.Name) + "_Data")))
                        found.Add(f.Name);
                foreach (var d in subs)
                    if (!d.Name.EndsWith("_Data", StringComparison.OrdinalIgnoreCase) && !Is(d, "Engine") && !Is(d, "Content") && !Is(d, "Paks"))
                        AddFolder(d, found);
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }

        static bool Is(DirectoryInfo d, string name) => d != null && d.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
    }
}
