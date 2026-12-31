using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace WattFlip
{
    static class Program
    {
        const string MutexName = @"Local\WattFlip", QuitEventName = @"Local\WattFlip.Quit";

        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                string arg = args.Length > 0 ? args[0] : "";
                if (arg == "--quit" || arg == "--uninstall") // used by the installer
                {
                    QuitRunning();
                    if (arg == "--uninstall")
                        PowerPlan.RemoveEco(File.Exists(Config.FilePath) ? Config.Load().Performance : PowerPlan.Balanced);
                    return 0;
                }
                using (new Mutex(true, MutexName, out bool first))
                using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName))
                {
                    if (!first) return 0;
                    SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                    Application.Run(new TrayApp(quit));
                }
                return 0;
            }
            catch (Exception e)
            {
                Log.Write("fatal: " + e);
                if (args.Length == 0) MessageBox.Show(e.Message, "WattFlip", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        static void QuitRunning()
        {
            if (!EventWaitHandle.TryOpenExisting(QuitEventName, out var quit)) return;
            using (quit) quit.Set();
            for (int i = 0; i < 100 && Mutex.TryOpenExisting(MutexName, out var m); i++)
            {
                m.Dispose();
                Thread.Sleep(100);
            }
        }
    }
}
