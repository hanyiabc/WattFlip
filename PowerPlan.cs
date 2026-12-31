using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace WattFlip
{
    static class PowerPlan
    {
        public static readonly Guid Balanced = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
        public static readonly Guid Eco = new Guid("ec0ec0ec-0000-4000-8000-000000000001");

        [DllImport("powrprof.dll")] static extern int PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("powrprof.dll")] static extern int PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr mem);

        public static Guid Active
        {
            get
            {
                int rc = PowerGetActiveScheme(IntPtr.Zero, out IntPtr p);
                if (rc != 0) throw new Win32Exception(rc);
                try { return Marshal.PtrToStructure<Guid>(p); }
                finally { LocalFree(p); }
            }
            set
            {
                int rc = PowerSetActiveScheme(IntPtr.Zero, ref value);
                if (rc != 0) throw new Win32Exception(rc);
            }
        }

        static string PowerCfg(string args)
        {
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
            };
            using (var p = Process.Start(info))
            {
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException($"powercfg {args} failed. {output.Trim()}");
                return output;
            }
        }

        static bool EcoExists => PowerCfg("/list").IndexOf(Eco.ToString(), StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Creates the Eco plan as a copy of the performance plan if it is missing, then writes its settings.</summary>
        public static void PrepareEco(Config cfg)
        {
            if (!EcoExists)
            {
                PowerCfg($"/duplicatescheme {cfg.Performance} {Eco}");
                Log.Write("created the Eco plan");
            }
            PowerCfg($"/changename {Eco} \"Eco (WattFlip)\" \"Cool and quiet. Managed by WattFlip.\"");
            foreach (var s in cfg.EcoSettings)
            {
                try
                {
                    PowerCfg($"/setacvalueindex {Eco} SUB_PROCESSOR {s.Key} {s.Value}");
                    PowerCfg($"/setdcvalueindex {Eco} SUB_PROCESSOR {s.Key} {s.Value}");
                }
                catch (InvalidOperationException e) { Log.Write("setting skipped: " + e.Message); }
            }
        }

        /// <summary>Uninstall: leave the PC on its original plan and remove the Eco plan.</summary>
        public static void RemoveEco(Guid performance)
        {
            if (!EcoExists) return;
            if (Active == Eco) Active = performance;
            PowerCfg($"/delete {Eco}");
        }
    }
}
