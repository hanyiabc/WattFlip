using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WattFlip
{
    enum Mode { Auto, Eco, Performance, Other }

    /// <summary>The tray icon and the switching logic. Everything runs on the UI thread except the game search.</summary>
    sealed class TrayApp : ApplicationContext
    {
        static readonly string StatePath = Path.Combine(Config.Folder, "mode.txt");

        readonly SynchronizationContext ui = SynchronizationContext.Current;
        readonly NotifyIcon icon = new NotifyIcon();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Dictionary<Mode, Icon> icons;
        readonly MenuItem status, auto, eco, performance, toggle;
        readonly HotkeyWindow hotkey;
        Config cfg;
        DateTime cfgTime;
        Mode mode;
        Guid? expected;
        string trigger;
        Stopwatch sinceGame;

        public TrayApp(WaitHandle quit)
        {
            bool firstRun = !File.Exists(Config.FilePath);
            if (firstRun)
            {
                Guid plan = PowerPlan.Active; // keep using whatever plan this PC already uses
                new Config { PerformancePlan = (plan == PowerPlan.Eco ? PowerPlan.Balanced : plan).ToString() }.Save();
            }
            cfgTime = File.GetLastWriteTimeUtc(Config.FilePath);
            cfg = Config.Load();
            PowerPlan.PrepareEco(cfg);
            if (!File.Exists(StatePath) || !Enum.TryParse(File.ReadAllText(StatePath), out mode) || mode > Mode.Performance)
                mode = Mode.Auto;

            icons = new[] { Mode.Eco, Mode.Performance, Mode.Other }.ToDictionary(m => m, DrawIcon);
            status = new MenuItem { Enabled = false };
            auto = new MenuItem("Auto (Performance for high-performance apps)", (s, e) => Try(() => SetMode(Mode.Auto, "menu"))) { RadioCheck = true };
            eco = new MenuItem("Eco", (s, e) => Try(() => SetMode(Mode.Eco, "menu"))) { RadioCheck = true };
            performance = new MenuItem("Performance", (s, e) => Try(() => SetMode(Mode.Performance, "menu"))) { RadioCheck = true };
            toggle = new MenuItem("Switch now\t" + cfg.Hotkey, (s, e) => Try(() => Toggle("menu"))) { DefaultItem = true };
            // The classic ContextMenu is a native Windows menu, which stays sharp at every DPI.
            icon.ContextMenu = new ContextMenu(new[]
            {
                status, new MenuItem("-"), auto, eco, performance, new MenuItem("-"), toggle,
                new MenuItem("Auto-detect high-performance apps", (s, e) => DetectGames()),
                new MenuItem("Edit high-performance apps and settings", (s, e) => Try(() => Process.Start("notepad.exe", $"\"{Config.FilePath}\""))),
                new MenuItem("Quit (back to Performance)", (s, e) => Quit())
            });
            icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Try(() => Toggle("click")); };
            Try(Step);
            UpdateIcon();
            icon.Visible = true;

            hotkey = new HotkeyWindow(() => Try(() => { Toggle("hotkey"); Notify($"{Current} mode is on"); }));
            if (!hotkey.Register(cfg.Hotkey))
                Notify($"The hotkey {cfg.Hotkey} is invalid or used by another program. Change it in the settings, then restart WattFlip.");

            timer.Tick += (s, e) => Try(Step, quiet: true);
            timer.Interval = cfg.CheckSeconds * 1000;
            timer.Start();
            ThreadPool.RegisterWaitForSingleObject(quit, (s, t) => ui.Post(_ => Quit(), null), null, -1, true);
            Log.Write("started, mode " + mode);
            if (firstRun) DetectGames();
        }

        Mode Current
        {
            get
            {
                Guid plan = PowerPlan.Active;
                return plan == PowerPlan.Eco ? Mode.Eco : plan == cfg.Performance ? Mode.Performance : Mode.Other;
            }
        }

        void Apply(Mode m, string why)
        {
            Guid plan = m == Mode.Eco ? PowerPlan.Eco : cfg.Performance;
            if (PowerPlan.Active != plan)
            {
                PowerPlan.Active = plan;
                Log.Write($"-> {m} ({why})");
            }
            expected = plan;
        }

        void SaveMode(Mode m)
        {
            mode = m;
            if (m != Mode.Other) File.WriteAllText(StatePath, m.ToString());
        }

        void SetMode(Mode m, string why)
        {
            SaveMode(m);
            Log.Write($"mode {m} ({why})");
            if (m == Mode.Auto)
            {
                sinceGame = null;
                AutoStep();
            }
            else Apply(m, why);
            UpdateIcon();
        }

        void Toggle(string why) => SetMode(Current == Mode.Eco ? Mode.Performance : Mode.Eco, why);

        void AutoStep()
        {
            string game = Games.FindRunning(cfg);
            if (game != null)
            {
                trigger = game;
                sinceGame = Stopwatch.StartNew();
                Apply(Mode.Performance, "auto: " + game);
            }
            else if (sinceGame == null || sinceGame.Elapsed.TotalSeconds >= cfg.AutoReturnSeconds)
            {
                trigger = null;
                sinceGame = null;
                Apply(Mode.Eco, "auto: no high-performance app running");
            }
        }

        void Step()
        {
            ReloadConfig();
            Guid plan = PowerPlan.Active;
            if (expected != null && plan != expected)
            {
                // Windows settings or another tool changed the plan: follow it, do not fight it.
                Log.Write($"plan changed outside WattFlip: {expected} -> {plan}");
                expected = plan;
                SaveMode(Current);
                Notify("Another program changed the power plan. Auto is off until you pick it again.");
            }
            if (mode == Mode.Auto) AutoStep();
            else if (expected == null) Apply(mode, "start");
            UpdateIcon();
        }

        void ReloadConfig()
        {
            DateTime t = File.GetLastWriteTimeUtc(Config.FilePath);
            if (t == cfgTime) return;
            cfgTime = t;
            try
            {
                var fresh = Config.Load();
                PowerPlan.PrepareEco(fresh);
                bool wasPerformance = Current == Mode.Performance;
                cfg = fresh;
                timer.Interval = cfg.CheckSeconds * 1000;
                if (Current == Mode.Eco) PowerPlan.Active = PowerPlan.Eco; // re-activate so edited values take effect
                else if (wasPerformance) Apply(Mode.Performance, "settings changed");
                Log.Write("settings reloaded");
            }
            catch (Exception e)
            {
                Log.Write("settings not loaded: " + e);
                Notify("config.json has a problem, keeping the old settings: " + e.Message);
            }
        }

        async void DetectGames()
        {
            try
            {
                var folders = Config.Load().GameFolders;
                var found = await Task.Run(() => Games.FindInstalled(folders));
                var fresh = Config.Load(); // read again so manual edits made meanwhile are kept
                var added = found.Except(fresh.PerformanceApps.Concat(fresh.IgnoredApps), StringComparer.OrdinalIgnoreCase)
                    .OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
                if (added.Count > 0)
                {
                    fresh.PerformanceApps.AddRange(added);
                    fresh.Save();
                    Step();
                }
                Log.Write("high-performance apps added: " + string.Join(", ", added));
                string names = string.Join(", ", added.Take(5).Select(Path.GetFileNameWithoutExtension)) +
                    (added.Count > 5 ? $" and {added.Count - 5} more" : "");
                Notify(added.Count == 0 ? "No new high-performance apps found" : $"Added {added.Count} high-performance app{(added.Count == 1 ? "" : "s")}: {names}");
            }
            catch (Exception e) { Fail(e); }
        }

        void Quit()
        {
            timer.Stop();
            Try(() => Apply(Mode.Performance, "quit"));
            hotkey.DestroyHandle();
            icon.Visible = false;
            icon.Dispose();
            ExitThread();
        }

        void UpdateIcon()
        {
            Mode cur = Current;
            string text = cur == Mode.Other ? "Other power plan" : cur.ToString();
            if (mode == Mode.Auto) text += trigger == null ? " (Auto)" : $" (Auto: {trigger})";
            status.Text = "Now: " + text;
            auto.Checked = mode == Mode.Auto;
            eco.Checked = mode == Mode.Eco;
            performance.Checked = mode == Mode.Performance;
            if (icon.Icon != icons[cur]) icon.Icon = icons[cur];
            string tip = "WattFlip: " + text;
            icon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        void Notify(string text) => icon.ShowBalloonTip(5000, "WattFlip", text, ToolTipIcon.None);

        void Fail(Exception e)
        {
            Log.Write("error: " + e);
            Notify("Something went wrong: " + e.Message);
        }

        void Try(Action action, bool quiet = false)
        {
            try { action(); }
            catch (Exception e)
            {
                if (quiet) Log.Write("error: " + e);
                else Fail(e);
            }
        }

        static Icon DrawIcon(Mode m)
        {
            Size size = SystemInformation.SmallIconSize;
            using (var bmp = new Bitmap(size.Width, size.Height))
            using (var g = Graphics.FromImage(bmp))
            {
                var color = m == Mode.Eco ? Color.FromArgb(0x22, 0xa3, 0x5a) : m == Mode.Performance ? Color.FromArgb(0xdc, 0x3b, 0x3b) : Color.FromArgb(0x80, 0x86, 0x8b);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.ScaleTransform(size.Width / 256f, size.Height / 256f);
                using (var back = new SolidBrush(color))
                using (var vein = new Pen(color, 14))
                using (var white = new Pen(Color.White, 16) { LineJoin = LineJoin.Round })
                {
                    g.FillEllipse(back, 4, 4, 248, 248);
                    if (m == Mode.Eco) // leaf
                    {
                        var leaf = Points(196, 60, 196, 120, 176, 166, 136, 184, 96, 172, 78, 140, 88, 100, 128, 72);
                        g.FillPolygon(Brushes.White, leaf);
                        g.DrawPolygon(white, leaf);
                        g.DrawLine(vein, 60, 204, 156, 108);
                        g.DrawLine(white, 56, 208, 92, 172);
                    }
                    else // bolt
                        g.FillPolygon(Brushes.White, Points(148, 36, 72, 144, 122, 144, 106, 220, 184, 108, 132, 108));
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        static Point[] Points(params int[] xy) =>
            Enumerable.Range(0, xy.Length / 2).Select(i => new Point(xy[2 * i], xy[2 * i + 1])).ToArray();
    }

    /// <summary>Hidden window that receives the global hotkey.</summary>
    sealed class HotkeyWindow : NativeWindow
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);

        readonly Action pressed;

        public HotkeyWindow(Action pressed)
        {
            this.pressed = pressed;
            CreateHandle(new CreateParams());
        }

        /// <summary>Registers text such as "Ctrl+Alt+P". Windows removes the hotkey when the window is destroyed.</summary>
        public bool Register(string text)
        {
            int modifiers = 0x4000; // no auto-repeat
            var parts = text.Split('+').Select(p => p.Trim()).ToList();
            foreach (string p in parts.Take(parts.Count - 1))
                switch (p.ToLowerInvariant())
                {
                    case "alt": modifiers |= 1; break;
                    case "ctrl": modifiers |= 2; break;
                    case "shift": modifiers |= 4; break;
                    case "win": modifiers |= 8; break;
                    default: return false;
                }
            string key = parts.Last();
            if (key.Length == 1 && char.IsDigit(key[0])) key = "D" + key;
            return Enum.TryParse(key, true, out Keys k) && RegisterHotKey(Handle, 1, modifiers, (int)k);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312) pressed();
            else base.WndProc(ref m);
        }
    }
}
