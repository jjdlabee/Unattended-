// PC Guard for Windows: one-file installer + control panel.
// Built with the C# compiler that ships with Windows (.NET Framework 4.x, C# 5): see build.ps1.
// The three guard scripts are embedded as resources and installed to %LOCALAPPDATA%\PCGuard.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("PC Guard")]
[assembly: AssemblyProduct("PC Guard")]
[assembly: AssemblyDescription("Keeps your PC on and blocked games off")]
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]

namespace PCGuard
{
    public static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main() { Run(false); }

        // scriptMode = true when started by PCGuard.ps1 (no .exe; used where Smart App Control blocks unsigned apps)
        public static void Run(bool scriptMode)
        {
            Guard.ScriptMode = scriptMode;
            try { SetProcessDPIAware(); } catch { }
            bool created;
            using (var mutex = new System.Threading.Mutex(true, "Local\\PCGuardApp", out created))
            {
                if (!created) return;
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }
    }

    static class Guard
    {
        public static readonly string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCGuard");
        static readonly string[] Scripts = { "roblox-guard.ps1", "install-guard.ps1", "enable-autolock.ps1", "reset-guard.ps1" };

        public static string ConfigPath { get { return Path.Combine(Dir, "guard-config.json"); } }
        public static string LogPath { get { return Path.Combine(Dir, "guard-log.txt"); } }
        public static string ListPath { get { return Path.Combine(Dir, "block-list.txt"); } }
        public static string SitePath { get { return Path.Combine(Dir, "site-list.txt"); } }
        public static string ExePath { get { return Path.Combine(Dir, "PCGuard.exe"); } }
        public static string StartupLink
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Roblox Guard.lnk"); }
        }
        static string[] AppLinks
        {
            get
            {
                return new[] {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "PC Guard.lnk"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "PC Guard.lnk")
                };
            }
        }

        public static bool ScriptMode;

        // What the Start menu / desktop shortcuts start
        static string LaunchTarget { get { return ScriptMode ? @"C:\Windows\System32\conhost.exe" : ExePath; } }
        static string LaunchArgs
        {
            get
            {
                return ScriptMode
                    ? "--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(Dir, "PCGuard.ps1") + "\""
                    : "";
            }
        }

        public static bool HasConfig { get { return File.Exists(ConfigPath); } }
        public static bool BlockOn { get { return File.Exists(StartupLink); } }

        // Writes the scripts, copies this exe into the install folder and makes Start menu + desktop
        // shortcuts. Returns true if any script changed (so a running guard should restart).
        public static bool InstallFiles()
        {
            Directory.CreateDirectory(Dir);
            bool changed = false;
            var asm = Assembly.GetExecutingAssembly();
            foreach (var name in Scripts)
            {
                byte[] data;
                using (var rs = asm.GetManifestResourceStream(name))
                {
                    if (rs == null) continue; // script mode: setup.ps1 already put the scripts in place
                    using (var ms = new MemoryStream()) { rs.CopyTo(ms); data = ms.ToArray(); }
                }
                string path = Path.Combine(Dir, name);
                if (!File.Exists(path) || !SameBytes(File.ReadAllBytes(path), data))
                {
                    File.WriteAllBytes(path, data);
                    changed = true;
                }
            }

            string self = Path.GetFullPath(Application.ExecutablePath);
            if (!ScriptMode && !string.Equals(self, Path.GetFullPath(ExePath), StringComparison.OrdinalIgnoreCase))
            {
                try { File.Copy(self, ExePath, true); } catch { }
            }

            var sb = new StringBuilder("$ws = New-Object -ComObject WScript.Shell; ");
            foreach (var link in AppLinks)
            {
                sb.Append("$l = $ws.CreateShortcut('" + Q(link) + "'); ");
                sb.Append("$l.TargetPath = '" + Q(LaunchTarget) + "'; $l.Arguments = '" + Q(LaunchArgs) + "'; ");
                sb.Append("$l.WorkingDirectory = '" + Q(Dir) + "'; ");
                if (ScriptMode) sb.Append("$l.IconLocation = 'C:\\Windows\\System32\\imageres.dll,101'; ");
                sb.Append("$l.Description = 'PC Guard'; $l.Save(); ");
            }
            RunCommand(sb.ToString());
            return changed;
        }

        public static void Uninstall()
        {
            RunScript("install-guard.ps1", "-Uninstall");
            RunScript("enable-autolock.ps1", "-Off");
            foreach (var link in AppLinks) { try { File.Delete(link); } catch { } }
            try { File.Delete(ResetCommand); } catch { }
            // Delete the install folder once this program has closed
            var psi = new ProcessStartInfo("cmd.exe",
                "/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"" + Dir + "\"");
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.WorkingDirectory = Path.GetTempPath();
            Process.Start(psi);
        }

        static string Q(string s) { return s.Replace("'", "''"); }

        static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public static void RunScript(string script, string args)
        {
            Run("-NoProfile -ExecutionPolicy Bypass -File \"" +
                Path.Combine(Dir, script) + "\" " + args);
        }

        static void RunCommand(string command)
        {
            Run("-NoProfile -ExecutionPolicy Bypass -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(command)));
        }

        static void Run(string args)
        {
            var psi = new ProcessStartInfo("powershell.exe", args);
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.WorkingDirectory = Dir;
            using (var p = Process.Start(psi)) { p.WaitForExit(60000); }
        }

        // ---- config (small JSON file shared with the PowerShell guard) ----

        public static string ReadTopic()
        {
            if (!HasConfig) return "";
            var m = Regex.Match(File.ReadAllText(ConfigPath), "\"ntfyTopic\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        public static void WriteTopic(string topic)
        {
            string text = File.ReadAllText(ConfigPath);
            text = Regex.Replace(text, "(\"ntfyTopic\"\\s*:\\s*\")[^\"]*(\")", "${1}" + topic + "${2}");
            File.WriteAllText(ConfigPath, text, new UTF8Encoding(true));
        }

        public static bool ValidTopic(string t) { return Regex.IsMatch(t ?? "", "^[A-Za-z0-9_-]{6,64}$"); }

        public static void SendTestAlert(string topic)
        {
            using (var wc = new WebClient())
            {
                wc.Headers["Title"] = "PC Guard: test alert";
                wc.Headers["Tags"] = "white_check_mark";
                wc.Encoding = Encoding.UTF8;
                wc.UploadString("https://ntfy.sh/" + topic,
                    "Alerts from " + Environment.MachineName + " are working. You'll get a ping here if someone opens a blocked app.");
            }
        }

        // Replaces (or adds) one top-level value in guard-config.json. jsonValue is raw JSON: "text", true, 12
        static void SetConfigValue(string key, string jsonValue)
        {
            string text = File.ReadAllText(ConfigPath);
            var rx = new Regex("(\"" + key + "\"\\s*:\\s*)(\"(?:[^\"\\\\]|\\\\.)*\"|true|false|-?\\d+)");
            if (rx.IsMatch(text)) text = rx.Replace(text, m => m.Groups[1].Value + jsonValue, 1);
            else
            {
                int end = text.LastIndexOf('}');
                text = text.Substring(0, end).TrimEnd() + ",\r\n    \"" + key + "\":  " + jsonValue + "\r\n}\r\n";
            }
            File.WriteAllText(ConfigPath, text, new UTF8Encoding(true));
        }

        public static bool ReadAllGames()
        {
            if (!HasConfig) return false;
            return Regex.IsMatch(File.ReadAllText(ConfigPath), "\"blockAllGames\"\\s*:\\s*true");
        }

        public static void WriteAllGames(bool on) { SetConfigValue("blockAllGames", on ? "true" : "false"); }

        public static bool ReadSiteBlock()
        {
            if (!HasConfig) return false;
            return Regex.IsMatch(File.ReadAllText(ConfigPath), "\"blockSites\"\\s*:\\s*true");
        }

        public static void WriteSiteBlock(bool on) { SetConfigValue("blockSites", on ? "true" : "false"); }

        public const string DefaultWarning =
            "{app} isn't allowed to be played on this PC.\n\nDon't use it without permission.\n\nIt has been closed and the owner has been notified.";

        public static string ReadWarning()
        {
            if (!HasConfig) return DefaultWarning;
            var m = Regex.Match(File.ReadAllText(ConfigPath), "\"warningText\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!m.Success) return DefaultWarning;
            string t = Regex.Unescape(m.Groups[1].Value);
            if (!t.Contains("{app}")) t = t.Replace("Roblox", "{app}"); // saved by an older version
            return t;
        }

        public static void WriteWarning(string text)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in text.Replace("\r\n", "\n"))
            {
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c < 32 || c > 126) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            SetConfigValue("warningText", sb.Append('"').ToString());
        }

        // ---- block list (block-list.txt, shared with the guard: one app per line, Name|process,process)

        public const string Header =
            "# PC Guard block list: one app per line, as  Name|process names (without .exe, * allowed, comma-separated)\r\n" +
            "# Edit it in PC Guard. Locked out? Press Win+R and type  pcguard-reset\r\n";

        public static List<BlockEntry> ReadList()
        {
            if (!File.Exists(ListPath)) return new List<BlockEntry> { BlockEntry.Roblox() };
            return ReadEntries(ListPath);
        }

        public static void WriteList(IEnumerable<BlockEntry> list) { WriteEntries(ListPath, Header, list); }

        static List<BlockEntry> ReadEntries(string path)
        {
            var list = new List<BlockEntry>();
            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                int bar = line.IndexOf('|');
                if (line.Length == 0 || line.StartsWith("#") || bar < 1) continue;
                list.Add(new BlockEntry { Name = line.Substring(0, bar).Trim(), Processes = line.Substring(bar + 1).Trim() });
            }
            return list;
        }

        static void WriteEntries(string path, string header, IEnumerable<BlockEntry> list)
        {
            var sb = new StringBuilder(header);
            foreach (var e in list) sb.Append(e.Name.Replace("|", "/")).Append('|').Append(e.Processes).Append("\r\n");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        // ---- game websites (site-list.txt, shared with the guard: Name|words in the tab title, comma-separated, * allowed)

        public const string SiteHeader =
            "# PC Guard game websites: one site per line, as  Name|words in its tab title (comma-separated, * allowed)\r\n" +
            "# Words match whole words, in any case. Edit it in PC Guard. Locked out? Press Win+R and type  pcguard-reset\r\n";

        // Same list as DefaultSites in roblox-guard.ps1
        static readonly string[] DefaultSiteLines = {
            "Poki|poki", "CrazyGames|crazygames,crazy games", "Coolmath Games|coolmath,coolmathgames", "Friv|friv",
            "Miniclip|miniclip", "Kongregate|kongregate", "Armor Games|armor games,armorgames", "Y8|y8 games,y8.com",
            "Lagged|lagged.com", "GamePix|gamepix", "Silvergames|silvergames", "Addicting Games|addicting games,addictinggames",
            "itch.io|itch.io", "Roblox website|- roblox,roblox.com", "now.gg|now.gg",
            "Cloud gaming|geforce now,xbox cloud gaming,boosteroid",
            ".io games|krunker,slither.io,agar.io,paper.io,diep.io,shell shockers,1v1.lol,zombs royale",
            "Unblocked games|unblocked games,unblocked game,free online games,play free online"
        };

        public static List<BlockEntry> DefaultSites()
        {
            return DefaultSiteLines.Select(l => new BlockEntry { Name = l.Split('|')[0], Processes = l.Split('|')[1] }).ToList();
        }

        public static List<BlockEntry> ReadSites() { return File.Exists(SitePath) ? ReadEntries(SitePath) : DefaultSites(); }

        public static void WriteSites(IEnumerable<BlockEntry> list) { WriteEntries(SitePath, SiteHeader, list); }

        // Never blocked (same list as the guard): Windows, PC Guard and the tools you'd use to fix things
        static readonly HashSet<string> Protected = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "explorer","taskmgr","systemsettings","applicationframehost","control","mmc","regedit","msconfig",
            "powershell","pwsh","powershell_ise","cmd","conhost","openconsole","windowsterminal","wt",
            "pcguard","pcguard-setup","claude","ntfy",
            "winlogon","logonui","lockapp","dwm","csrss","lsass","services","smss","wininit","svchost","sihost",
            "ctfmon","fontdrvhost","dllhost","rundll32","runtimebroker","shellexperiencehost","startmenuexperiencehost",
            "searchhost","searchapp","searchui","textinputhost","securityhealthsystray","securityhealthservice",
            "msmpeng","audiodg","system","idle","registry"
        };

        // Returns why this program can't be blocked, or null if it can
        public static string WhyProtected(string processName, string path)
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
            if (Protected.Contains(processName)) return "it's needed to use or fix the PC (or it's PC Guard itself)";
            if (!string.IsNullOrEmpty(path) && path.StartsWith(win, StringComparison.OrdinalIgnoreCase)) return "it's part of Windows";
            return null;
        }

        public static string ResetCommand
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Microsoft\\WindowsApps\\pcguard-reset.cmd");
            }
        }

        // ---- auto-lock (Windows screen saver with sign-in on resume) ----

        public static bool AutoLockOn
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                {
                    if (k == null) return false;
                    return "1".Equals(k.GetValue("ScreenSaveActive") as string)
                        && "1".Equals(k.GetValue("ScreenSaverIsSecure") as string)
                        && (k.GetValue("SCRNSAVE.EXE") as string ?? "") != "";
                }
            }
        }

        public static int AutoLockMinutes
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                {
                    int secs;
                    if (k != null && int.TryParse(k.GetValue("ScreenSaveTimeOut") as string, out secs) && secs >= 60)
                        return Math.Min(120, secs / 60);
                    return 5;
                }
            }
        }
    }

    // ---------------------------------------------------------------- UI

    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(15, 17, 21);
        public static readonly Color Card = Color.FromArgb(25, 28, 35);
        public static readonly Color Inset = Color.FromArgb(12, 14, 18);
        public static readonly Color Border = Color.FromArgb(40, 44, 54);
        public static readonly Color Text = Color.FromArgb(232, 234, 237);
        public static readonly Color Muted = Color.FromArgb(154, 160, 166);
        public static readonly Color Green = Color.FromArgb(34, 197, 94);
        public static readonly Color Red = Color.FromArgb(239, 68, 68);
        public static readonly Color Blue = Color.FromArgb(59, 130, 246);
        public static readonly Color Off = Color.FromArgb(60, 65, 77);

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    class Card : Panel
    {
        public Color Fill = Theme.Card;
        public Card() { DoubleBuffered = true; BackColor = Theme.Bg; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Theme.Rounded(r, 12 * MainForm.Scale))
            using (var b = new SolidBrush(Fill))
            using (var pen = new Pen(Theme.Border))
            {
                e.Graphics.FillPath(b, path);
                e.Graphics.DrawPath(pen, path);
            }
        }
    }

    class Toggle : Control
    {
        bool on;
        public event EventHandler Toggled;
        public Toggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Cursor = Cursors.Hand;
            BackColor = Theme.Card;
        }
        public bool Checked { get { return on; } set { on = value; Invalidate(); } }
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!Enabled) return;
            if (Toggled != null) Toggled(this, EventArgs.Empty);
        }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            Color track = on ? Theme.Green : Theme.Off;
            if (!Enabled) track = Color.FromArgb(120, track);
            using (var path = Theme.Rounded(r, r.Height / 2))
            using (var b = new SolidBrush(track)) g.FillPath(b, path);
            float k = r.Height - 6;
            float x = on ? r.Right - k - 3 : r.X + 3;
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, x, r.Y + 3, k, k);
        }
    }

    class MainForm : Form
    {
        public static new float Scale = 1f;
        static int S(float v) { return (int)Math.Round(v * Scale); }

        Label topicLabel, statusLabel, blockState, lockState, blockSummary;
        Toggle blockToggle, lockToggle;
        NumericUpDown minutes;
        Button copyBtn, testBtn;
        LinkLabel changeLink, chooseLink, sitesLink;
        bool busy, loading = true;

        public MainForm()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96f;

            Text = "PC Guard";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(S(520), S(632));
            Icon = MakeIcon();

            // Header
            var shield = new PictureBox { Image = MakeShield(S(44)), Location = new Point(S(28), S(26)), Size = new Size(S(44), S(44)), BackColor = Theme.Bg };
            Controls.Add(shield);
            Controls.Add(MakeLabel("PC Guard", new Font("Segoe UI Semibold", 20f), Theme.Text, S(82), S(20), S(400), S(40), Theme.Bg));
            Controls.Add(MakeLabel("Keeps your PC on and blocked games off.", Font, Theme.Muted, S(84), S(56), S(400), S(22), Theme.Bg));

            // Card: phone alerts
            var alerts = new Card { Location = new Point(S(24), S(96)), Size = new Size(S(472), S(214)) };
            Controls.Add(alerts);
            alerts.Controls.Add(Caption("PHONE ALERTS", S(20), S(16)));
            var inset = new Card { Fill = Theme.Inset, BackColor = Theme.Card, Location = new Point(S(20), S(42)), Size = new Size(S(432), S(58)) };
            alerts.Controls.Add(inset);
            topicLabel = MakeLabel("…", new Font("Consolas", 15f, FontStyle.Bold), Theme.Green, S(2), S(2), S(428), S(54), Theme.Inset);
            topicLabel.TextAlign = ContentAlignment.MiddleCenter;
            inset.Controls.Add(topicLabel);
            alerts.Controls.Add(MakeLabel(
                "Install the free ntfy app on your phone, tap +, enter this code, keep the server as ntfy.sh, then tap Subscribe.",
                new Font("Segoe UI", 9f), Theme.Muted, S(20), S(108), S(432), S(40), Theme.Card));
            copyBtn = MakeButton("Copy code", Theme.Blue, S(20), S(158), S(120));
            copyBtn.Click += delegate { if (topicLabel.Text.Length > 2) { Clipboard.SetText(topicLabel.Text); Flash("Code copied"); } };
            alerts.Controls.Add(copyBtn);
            testBtn = MakeButton("Send test alert", Theme.Off, S(150), S(158), S(150));
            testBtn.Click += OnTest;
            alerts.Controls.Add(testBtn);
            changeLink = MakeLink("Use a different code", S(316), S(166));
            changeLink.LinkClicked += OnChangeCode;
            alerts.Controls.Add(changeLink);

            // Card: Roblox block
            var block = new Card { Location = new Point(S(24), S(326)), Size = new Size(S(472), S(112)) };
            Controls.Add(block);
            block.Controls.Add(MakeLabel("App block", new Font("Segoe UI Semibold", 12f), Theme.Text, S(20), S(16), S(300), S(26), Theme.Card));
            blockState = MakeLabel("", new Font("Segoe UI Semibold", 8.5f), Theme.Muted, S(330), S(36), S(60), S(20), Theme.Card);
            blockState.TextAlign = ContentAlignment.MiddleRight;
            block.Controls.Add(blockState);
            blockSummary = MakeLabel("", new Font("Segoe UI", 9f), Theme.Muted, S(20), S(46), S(330), S(36), Theme.Card);
            block.Controls.Add(blockSummary);
            chooseLink = MakeLink("Choose apps and message…", S(20), S(84));
            chooseLink.BackColor = Theme.Card;
            chooseLink.LinkColor = Theme.Blue;
            chooseLink.LinkClicked += delegate { OnChooseApps(false); };
            block.Controls.Add(chooseLink);
            sitesLink = MakeLink("Game websites…", S(222), S(84));
            sitesLink.BackColor = Theme.Card;
            sitesLink.LinkColor = Theme.Blue;
            sitesLink.LinkClicked += delegate { OnChooseSites(); };
            block.Controls.Add(sitesLink);
            blockToggle = new Toggle { Location = new Point(S(396), S(34)), Size = new Size(S(56), S(30)) };
            blockToggle.Toggled += OnBlockToggle;
            block.Controls.Add(blockToggle);

            // Card: auto-lock
            var lck = new Card { Location = new Point(S(24), S(454)), Size = new Size(S(472), S(104)) };
            Controls.Add(lck);
            lck.Controls.Add(MakeLabel("Auto-lock", new Font("Segoe UI Semibold", 12f), Theme.Text, S(20), S(16), S(300), S(26), Theme.Card));
            lockState = MakeLabel("", new Font("Segoe UI Semibold", 8.5f), Theme.Muted, S(330), S(36), S(60), S(20), Theme.Card);
            lockState.TextAlign = ContentAlignment.MiddleRight;
            lck.Controls.Add(lockState);
            lck.Controls.Add(MakeLabel("Locks the PC when nobody has used it for", new Font("Segoe UI", 9f), Theme.Muted, S(20), S(50), S(250), S(22), Theme.Card));
            minutes = new NumericUpDown { Minimum = 1, Maximum = 120, Value = 5, Location = new Point(S(268), S(47)), Width = S(52),
                BackColor = Theme.Inset, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 9f) };
            minutes.ValueChanged += OnMinutesChanged;
            lck.Controls.Add(minutes);
            lck.Controls.Add(MakeLabel("min", new Font("Segoe UI", 9f), Theme.Muted, S(324), S(50), S(40), S(22), Theme.Card));
            lockToggle = new Toggle { Location = new Point(S(396), S(34)), Size = new Size(S(56), S(30)) };
            lockToggle.Toggled += OnLockToggle;
            lck.Controls.Add(lockToggle);

            // Footer
            Controls.Add(MakeLabel("Locked out or blocked the wrong app? Press Win+R and type  pcguard-reset",
                new Font("Segoe UI", 8.5f), Theme.Muted, S(28), S(570), S(464), S(20), Theme.Bg));
            var logLink = MakeLink("Open log", S(28), S(598));
            logLink.LinkClicked += delegate { if (File.Exists(Guard.LogPath)) Process.Start("notepad.exe", "\"" + Guard.LogPath + "\""); else Flash("Nothing logged yet"); };
            Controls.Add(logLink);
            var uninstall = MakeLink("Uninstall", S(100), S(598));
            uninstall.LinkClicked += OnUninstall;
            Controls.Add(uninstall);
            statusLabel = MakeLabel("", new Font("Segoe UI", 9f), Theme.Muted, S(200), S(598), S(292), S(22), Theme.Bg);
            statusLabel.TextAlign = ContentAlignment.MiddleRight;
            Controls.Add(statusLabel);

            Shown += OnShownAsync;
        }

        // ---- startup: install or update, then show state

        async void OnShownAsync(object sender, EventArgs e)
        {
            SetBusy(true, Guard.HasConfig ? "Checking…" : "Setting up PC Guard…");
            bool firstRun = !Guard.HasConfig;
            try
            {
                await Task.Run(() =>
                {
                    bool changed = Guard.InstallFiles();
                    // First run turns the block on (this also creates the config with a new private code).
                    // Updated scripts restart a running guard.
                    if (firstRun || (changed && Guard.BlockOn)) Guard.RunScript("install-guard.ps1", "");
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Setup failed: " + ex.Message, "PC Guard", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            SetBusy(false, firstRun ? "Installed. The app block is on." : "");
            RefreshState();
            loading = false;
            if (firstRun && Guard.HasConfig) OnChooseApps(true); // pick what to block right away
        }

        void OnChooseApps(bool firstRun)
        {
            if (busy || !Guard.HasConfig) return;
            if (BlockListDialog.Edit(this, firstRun))
            {
                Flash(Guard.BlockOn ? "Saved. The guard picks it up in a few seconds." : "Saved. Turn the app block on to use it.");
                RefreshState();
            }
        }

        void OnChooseSites()
        {
            if (busy || !Guard.HasConfig) return;
            if (SitesDialog.Edit(this))
            {
                Flash(Guard.BlockOn ? "Saved. The guard picks it up in a few seconds." : "Saved. Turn the app block on to use it.");
                RefreshState();
            }
        }

        void RefreshState()
        {
            string topic = Guard.ReadTopic();
            topicLabel.Text = topic.Length > 0 ? topic : "(not set up)";
            blockToggle.Checked = Guard.BlockOn;
            var names = Guard.ReadList().Select(x => x.Name).ToList();
            if (Guard.ReadAllGames()) names.Add("all games");
            if (Guard.ReadSiteBlock()) names.Add("game websites");
            blockSummary.Text = names.Count == 0 ? "Nothing chosen yet." : "Blocking: " + string.Join(", ", names);
            blockState.Text = blockToggle.Checked ? "ON" : "OFF";
            blockState.ForeColor = blockToggle.Checked ? Theme.Green : Theme.Muted;
            lockToggle.Checked = Guard.AutoLockOn;
            lockState.Text = lockToggle.Checked ? "ON" : "OFF";
            lockState.ForeColor = lockToggle.Checked ? Theme.Green : Theme.Muted;
            bool wasLoading = loading;
            loading = true;
            minutes.Value = Guard.AutoLockMinutes;
            loading = wasLoading;
        }

        void SetBusy(bool b, string status)
        {
            busy = b;
            blockToggle.Enabled = lockToggle.Enabled = minutes.Enabled = testBtn.Enabled = copyBtn.Enabled = changeLink.Enabled = chooseLink.Enabled = sitesLink.Enabled = !b;
            UseWaitCursor = b;
            statusLabel.Text = status ?? "";
        }

        async Task Work(string status, Action action, string done)
        {
            if (busy) return;
            SetBusy(true, status);
            string result = done;
            try { await Task.Run(action); }
            catch (Exception ex) { result = "Failed: " + ex.Message; }
            SetBusy(false, result);
            RefreshState();
        }

        async void OnBlockToggle(object sender, EventArgs e)
        {
            bool turnOn = !blockToggle.Checked;
            await Work(turnOn ? "Turning the app block on…" : "Turning the app block off…",
                () => Guard.RunScript("install-guard.ps1", turnOn ? "" : "-Uninstall"),
                turnOn ? "App block is on" : "App block is off");
        }

        async void OnLockToggle(object sender, EventArgs e)
        {
            bool turnOn = !lockToggle.Checked;
            int mins = (int)minutes.Value;
            await Work(turnOn ? "Turning auto-lock on…" : "Turning auto-lock off…",
                () => Guard.RunScript("enable-autolock.ps1", turnOn ? "-Minutes " + mins : "-Off"),
                turnOn ? "Auto-lock is on" : "Auto-lock is off");
        }

        async void OnMinutesChanged(object sender, EventArgs e)
        {
            if (loading || !lockToggle.Checked) return;
            int mins = (int)minutes.Value;
            await Work("Saving…", () => Guard.RunScript("enable-autolock.ps1", "-Minutes " + mins),
                "Locks after " + mins + " min idle");
        }

        async void OnTest(object sender, EventArgs e)
        {
            string topic = Guard.ReadTopic();
            if (!Guard.ValidTopic(topic)) { Flash("Set a code first"); return; }
            await Work("Sending test alert…", () => Guard.SendTestAlert(topic), "Test alert sent. Check your phone.");
        }

        async void OnChangeCode(object sender, LinkLabelLinkClickedEventArgs e)
        {
            string current = Guard.ReadTopic();
            string entered = CodeDialog.Ask(this, current);
            if (entered == null || entered == current) return;
            await Work("Saving code…", () =>
            {
                Guard.WriteTopic(entered);
                if (Guard.BlockOn) Guard.RunScript("install-guard.ps1", ""); // restart guard with new code
            }, "Code saved");
        }

        void OnUninstall(object sender, LinkLabelLinkClickedEventArgs e)
        {
            var answer = MessageBox.Show(this,
                "This turns off the app block and auto-lock, and removes PC Guard from this PC, including its log and your alert code.\n\nUninstall PC Guard?",
                "Uninstall PC Guard", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes) return;
            SetBusy(true, "Uninstalling…");
            Task.Run(() => Guard.Uninstall()).ContinueWith(t => BeginInvoke(new Action(() =>
            {
                MessageBox.Show(this, "PC Guard has been removed.", "PC Guard");
                Close();
            })));
        }

        void Flash(string text) { statusLabel.Text = text; }

        // ---- small builders

        static Label MakeLabel(string text, Font font, Color color, int x, int y, int w, int h, Color back)
        {
            return new Label { Text = text, Font = font, ForeColor = color, BackColor = back,
                Location = new Point(x, y), Size = new Size(w, h), UseMnemonic = false };
        }

        static Label Caption(string text, int x, int y)
        {
            return MakeLabel(text, new Font("Segoe UI Semibold", 8.5f), Theme.Muted, x, y, S(300), S(20), Theme.Card);
        }

        static Button MakeButton(string text, Color back, int x, int y, int w)
        {
            var b = new Button { Text = text, BackColor = back, ForeColor = Color.White, FlatStyle = FlatStyle.Flat,
                Location = new Point(x, y), Size = new Size(w, S(36)), Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Semibold", 9.5f) };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = ControlPaint.Light(back, 0.2f);
            return b;
        }

        static LinkLabel MakeLink(string text, int x, int y)
        {
            var l = new LinkLabel { Text = text, AutoSize = true, Location = new Point(x, y),
                LinkColor = Theme.Muted, ActiveLinkColor = Theme.Text, VisitedLinkColor = Theme.Muted,
                DisabledLinkColor = Theme.Off, LinkBehavior = LinkBehavior.HoverUnderline, BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 9f) };
            return l;
        }

        static Bitmap MakeShield(int size)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size;
                var p = new GraphicsPath();
                p.AddBezier(s * .5f, s * .04f, s * .68f, s * .14f, s * .82f, s * .16f, s * .92f, s * .17f);
                p.AddBezier(s * .92f, s * .17f, s * .93f, s * .62f, s * .78f, s * .84f, s * .5f, s * .97f);
                p.AddBezier(s * .5f, s * .97f, s * .22f, s * .84f, s * .07f, s * .62f, s * .08f, s * .17f);
                p.AddBezier(s * .08f, s * .17f, s * .18f, s * .16f, s * .32f, s * .14f, s * .5f, s * .04f);
                p.CloseFigure();
                using (var b = new LinearGradientBrush(new RectangleF(0, 0, s, s), Color.FromArgb(52, 211, 153), Color.FromArgb(22, 163, 74), 90f))
                    g.FillPath(b, p);
                using (var pen = new Pen(Color.White, s * .09f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[] { new PointF(s * .3f, s * .5f), new PointF(s * .45f, s * .65f), new PointF(s * .71f, s * .37f) });
            }
            return bmp;
        }

        static Icon MakeIcon()
        {
            using (var bmp = MakeShield(64)) return Icon.FromHandle(bmp.GetHicon());
        }
    }

    // Dialog to type or paste a different alert code (for example, the one from your other PC)
    static class CodeDialog
    {
        public static string Ask(IWin32Window owner, string current)
        {
            Func<float, int> S = v => (int)Math.Round(v * MainForm.Scale);
            using (var f = new Form())
            {
                f.Text = "Alert code";
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.MaximizeBox = f.MinimizeBox = false;
                f.StartPosition = FormStartPosition.CenterParent;
                f.BackColor = Theme.Bg; f.ForeColor = Theme.Text;
                f.Font = new Font("Segoe UI", 9.5f);
                f.AutoScaleMode = AutoScaleMode.None;
                f.ClientSize = new Size(S(420), S(170));
                var info = new Label { Text = "Paste the code from your other PC to send all alerts to the same place. Letters, numbers, - and _ only (6 to 64).",
                    Location = new Point(S(16), S(14)), Size = new Size(S(388), S(42)), ForeColor = Theme.Muted };
                var box = new TextBox { Text = current, Location = new Point(S(16), S(64)), Width = S(388),
                    Font = new Font("Consolas", 12f), BackColor = Theme.Inset, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
                var err = new Label { Location = new Point(S(16), S(98)), Size = new Size(S(388), S(20)), ForeColor = Theme.Red };
                var ok = new Button { Text = "Save", Location = new Point(S(228), S(124)), Size = new Size(S(84), S(32)),
                    BackColor = Theme.Blue, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
                ok.FlatAppearance.BorderSize = 0;
                var cancel = new Button { Text = "Cancel", Location = new Point(S(320), S(124)), Size = new Size(S(84), S(32)),
                    BackColor = Theme.Off, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.Cancel };
                cancel.FlatAppearance.BorderSize = 0;
                string result = null;
                ok.Click += delegate
                {
                    string t = box.Text.Trim();
                    if (!Guard.ValidTopic(t)) { err.Text = "That code isn't valid."; return; }
                    result = t; f.DialogResult = DialogResult.OK;
                };
                f.Controls.AddRange(new Control[] { info, box, err, ok, cancel });
                f.AcceptButton = ok; f.CancelButton = cancel;
                return f.ShowDialog(owner) == DialogResult.OK ? result : null;
            }
        }
    }

    class BlockEntry
    {
        public string Name;
        public string Processes; // comma-separated process names, without .exe, * allowed
        public static BlockEntry Roblox() { return new BlockEntry { Name = "Roblox", Processes = "*roblox*,bloxstrap,fishstrap" }; }
        public override string ToString() { return Name + "      (" + Processes + ")"; }
    }

    // Choose what's blocked, "Block all games" and the warning message. Shown on first run and from "Choose apps".
    static class BlockListDialog
    {
        public static bool Edit(IWin32Window owner, bool firstRun)
        {
            Func<float, int> S = v => (int)Math.Round(v * MainForm.Scale);
            using (var f = new Form())
            {
                f.Text = firstRun ? "Set up PC Guard" : "Blocked apps";
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.MaximizeBox = f.MinimizeBox = false;
                f.StartPosition = FormStartPosition.CenterParent;
                f.BackColor = Theme.Bg; f.ForeColor = Theme.Text;
                f.Font = new Font("Segoe UI", 9.5f);
                f.AutoScaleMode = AutoScaleMode.None;
                f.ClientSize = new Size(S(540), S(668));
                var small = new Font("Segoe UI", 9f);

                Func<string, Font, Color, int, int, int, int, Label> L = (t, font, c, x, y, w, h) =>
                    new Label { Text = t, Font = font, ForeColor = c, BackColor = Theme.Bg, Location = new Point(x, y), Size = new Size(w, h), UseMnemonic = false };

                f.Controls.Add(L(firstRun ? "What should be blocked?" : "Blocked apps", new Font("Segoe UI Semibold", 14f), Theme.Text, S(20), S(14), S(500), S(30)));
                f.Controls.Add(L("If one of these is opened, it's closed, a warning names it, your phone gets an alert and the PC locks. Roblox is on the list to start with.",
                    small, Theme.Muted, S(20), S(46), S(500), S(36)));

                var list = new ListBox { Location = new Point(S(20), S(88)), Size = new Size(S(500), S(150)), BackColor = Theme.Inset,
                    ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10f), IntegralHeight = false };
                foreach (var e in Guard.ReadList()) list.Items.Add(e);
                f.Controls.Add(list);

                var err = L("", small, Theme.Red, S(20), S(286), S(500), S(20));
                f.Controls.Add(err);

                Action<string, string, string> add = (name, proc, path) =>
                {
                    err.Text = "";
                    string why = Guard.WhyProtected(proc, path);
                    if (why != null) { err.Text = name + " can't be blocked: " + why + "."; return; }
                    foreach (BlockEntry x in list.Items)
                        if (x.Processes.Split(',').Any(q => string.Equals(q.Trim(), proc, StringComparison.OrdinalIgnoreCase)))
                        { err.Text = name + " is already on the list."; return; }
                    list.Items.Add(new BlockEntry { Name = name, Processes = proc.ToLowerInvariant() });
                    list.SelectedIndex = list.Items.Count - 1;
                };

                var addRunning = Btn("+ Running app", Theme.Blue, S(20), S(246), S(150), S);
                addRunning.Click += delegate
                {
                    var pick = ProcessPicker.Pick(f);
                    if (pick != null) add(pick[0], pick[1], pick[2]);
                };
                var addExe = Btn("+ Browse for .exe", Theme.Off, S(178), S(246), S(160), S);
                addExe.Click += delegate
                {
                    using (var o = new OpenFileDialog { Filter = "Programs (*.exe)|*.exe", Title = "Choose the game or app to block" })
                    {
                        if (o.ShowDialog(f) != DialogResult.OK) return;
                        string proc = Path.GetFileNameWithoutExtension(o.FileName);
                        string name = "";
                        try { name = FileVersionInfo.GetVersionInfo(o.FileName).FileDescription; } catch { }
                        if (string.IsNullOrWhiteSpace(name)) name = proc;
                        add(name.Trim(), proc, o.FileName);
                    }
                };
                var remove = Btn("Remove", Theme.Off, S(420), S(246), S(100), S);
                remove.Click += delegate { if (list.SelectedIndex >= 0) list.Items.RemoveAt(list.SelectedIndex); err.Text = ""; };
                f.Controls.AddRange(new Control[] { addRunning, addExe, remove });

                var games = new Toggle { Location = new Point(S(20), S(318)), Size = new Size(S(56), S(30)), BackColor = Theme.Bg, Checked = Guard.ReadAllGames() };
                games.Toggled += delegate { games.Checked = !games.Checked; };
                f.Controls.Add(games);
                f.Controls.Add(L("Block all games", new Font("Segoe UI Semibold", 11f), Theme.Text, S(88), S(314), S(420), S(24)));
                f.Controls.Add(L("Anything installed by Steam, Epic, EA, Ubisoft, Riot, GOG, Battle.net, Rockstar or the Xbox app. Games installed elsewhere need adding above.",
                    small, Theme.Muted, S(88), S(338), S(432), S(36)));

                f.Controls.Add(L("Warning message", new Font("Segoe UI Semibold", 11f), Theme.Text, S(20), S(388), S(300), S(24)));
                f.Controls.Add(L("{app} is replaced by the name of the app that was opened.", small, Theme.Muted, S(20), S(412), S(500), S(20)));
                var msg = new TextBox { Multiline = true, Location = new Point(S(20), S(436)), Size = new Size(S(500), S(92)), BackColor = Theme.Inset,
                    ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10f), ScrollBars = ScrollBars.Vertical,
                    Text = Guard.ReadWarning().Replace("\n", "\r\n") };
                f.Controls.Add(msg);
                var resetMsg = new LinkLabel { Text = "Use the default message", AutoSize = true, Location = new Point(S(20), S(532)), LinkColor = Theme.Muted,
                    ActiveLinkColor = Theme.Text, LinkBehavior = LinkBehavior.HoverUnderline, Font = small };
                resetMsg.LinkClicked += delegate { msg.Text = Guard.DefaultWarning.Replace("\n", "\r\n"); };
                f.Controls.Add(resetMsg);

                f.Controls.Add(L("Always allowed, so you can't lock yourself out: Windows, Task Manager, Settings, PowerShell, PC Guard and Claude. Locked out anyway? Press Win+R and type  pcguard-reset",
                    small, Theme.Muted, S(20), S(556), S(500), S(56)));

                var ok = Btn(firstRun ? "Save and start blocking" : "Save", Theme.Green, firstRun ? S(300) : S(328), S(620), firstRun ? S(220) : S(92), S);
                var cancel = Btn(firstRun ? "Skip" : "Cancel", Theme.Off, firstRun ? S(200) : S(428), S(620), S(92), S);
                cancel.DialogResult = DialogResult.Cancel;
                bool saved = false;
                ok.Click += delegate
                {
                    try
                    {
                        Guard.WriteList(list.Items.Cast<BlockEntry>());
                        Guard.WriteAllGames(games.Checked);
                        string t = msg.Text.Trim();
                        Guard.WriteWarning(t.Length > 0 ? t : Guard.DefaultWarning);
                        saved = true;
                        f.DialogResult = DialogResult.OK;
                    }
                    catch (Exception ex) { err.Text = "Couldn't save: " + ex.Message; }
                };
                f.Controls.AddRange(new Control[] { ok, cancel });
                f.CancelButton = cancel;
                f.ShowDialog(owner);
                return saved;
            }
        }

        static Button Btn(string text, Color back, int x, int y, int w, Func<float, int> S)
        {
            var b = new Button { Text = text, BackColor = back, ForeColor = Color.White, FlatStyle = FlatStyle.Flat,
                Location = new Point(x, y), Size = new Size(w, S(34)), Cursor = Cursors.Hand, Font = new Font("Segoe UI Semibold", 9.5f) };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }
    }

    // Game websites: on/off and the list of sites, matched against the title of the tab that's showing
    static class SitesDialog
    {
        public static bool Edit(IWin32Window owner)
        {
            Func<float, int> S = v => (int)Math.Round(v * MainForm.Scale);
            using (var f = new Form())
            {
                f.Text = "Game websites";
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.MaximizeBox = f.MinimizeBox = false;
                f.StartPosition = FormStartPosition.CenterParent;
                f.BackColor = Theme.Bg; f.ForeColor = Theme.Text;
                f.Font = new Font("Segoe UI", 9.5f);
                f.AutoScaleMode = AutoScaleMode.None;
                f.ClientSize = new Size(S(540), S(604));
                var small = new Font("Segoe UI", 9f);

                Func<string, Font, Color, int, int, int, int, Label> L = (t, font, c, x, y, w, h) =>
                    new Label { Text = t, Font = font, ForeColor = c, BackColor = Theme.Bg, Location = new Point(x, y), Size = new Size(w, h), UseMnemonic = false };

                var on = new Toggle { Location = new Point(S(20), S(20)), Size = new Size(S(56), S(30)), BackColor = Theme.Bg, Checked = Guard.ReadSiteBlock() };
                on.Toggled += delegate { on.Checked = !on.Checked; };
                f.Controls.Add(on);
                f.Controls.Add(L("Block game websites", new Font("Segoe UI Semibold", 14f), Theme.Text, S(88), S(16), S(430), S(30)));
                f.Controls.Add(L("If a browser tab showing one of these is open, the tab is closed, a warning names the site, your phone gets an alert and the PC locks.",
                    small, Theme.Muted, S(88), S(48), S(432), S(36)));

                var list = new ListBox { Location = new Point(S(20), S(94)), Size = new Size(S(500), S(220)), BackColor = Theme.Inset,
                    ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10f), IntegralHeight = false };
                foreach (var e in Guard.ReadSites()) list.Items.Add(e);
                f.Controls.Add(list);

                f.Controls.Add(L("Add a site: its name or words in its tab title, for example  Poki  or  unblocked games", small, Theme.Muted, S(20), S(322), S(500), S(20)));
                var box = new TextBox { Location = new Point(S(20), S(346)), Width = S(392), Font = new Font("Segoe UI", 10.5f),
                    BackColor = Theme.Inset, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
                f.Controls.Add(box);
                var err = L("", small, Theme.Red, S(20), S(420), S(500), S(20));
                f.Controls.Add(err);

                var add = Btn("+ Add", Theme.Blue, S(420), S(344), S(100), S);
                add.Click += delegate
                {
                    err.Text = "";
                    string t = Regex.Replace(box.Text.Replace("|", " ").Replace(",", " "), "\\s+", " ").Trim();
                    if (t.Length < 3) { err.Text = "Type at least 3 letters."; return; }
                    if (Regex.IsMatch(t, "^[*\\s]*$") || Regex.IsMatch(t, "(?i)^\\*?\\s*(claude|github|ntfy|pc guard)\\s*\\*?$"))
                    { err.Text = "That would match too much, or a page that's always allowed."; return; }
                    foreach (BlockEntry x in list.Items)
                        if (x.Processes.Split(',').Any(q => string.Equals(q.Trim(), t, StringComparison.OrdinalIgnoreCase)))
                        { err.Text = t + " is already on the list."; return; }
                    list.Items.Add(new BlockEntry { Name = t, Processes = t.ToLowerInvariant() });
                    list.SelectedIndex = list.Items.Count - 1;
                    box.Text = "";
                };
                f.Controls.Add(add);

                var remove = Btn("Remove", Theme.Off, S(20), S(384), S(100), S);
                remove.Click += delegate { if (list.SelectedIndex >= 0) list.Items.RemoveAt(list.SelectedIndex); err.Text = ""; };
                f.Controls.Add(remove);
                var defaults = new LinkLabel { Text = "Put back the starting list", AutoSize = true, Location = new Point(S(136), S(392)), LinkColor = Theme.Muted,
                    ActiveLinkColor = Theme.Text, LinkBehavior = LinkBehavior.HoverUnderline, Font = small };
                defaults.LinkClicked += delegate { list.Items.Clear(); foreach (var e in Guard.DefaultSites()) list.Items.Add(e); err.Text = ""; };
                f.Controls.Add(defaults);

                f.Controls.Add(L("Works in Chrome, Edge, Firefox, Brave, Opera and Vivaldi. Only the tab that's showing is checked, so a game in a background tab is caught when someone switches to it. " +
                    "Claude, GitHub and ntfy pages are always allowed. Closed the wrong tab? Remove the site here, or press Win+R and type  pcguard-reset",
                    small, Theme.Muted, S(20), S(446), S(500), S(92)));

                var ok = Btn("Save", Theme.Green, S(328), S(556), S(92), S);
                var cancel = Btn("Cancel", Theme.Off, S(428), S(556), S(92), S);
                cancel.DialogResult = DialogResult.Cancel;
                bool saved = false;
                ok.Click += delegate
                {
                    try
                    {
                        Guard.WriteSites(list.Items.Cast<BlockEntry>());
                        Guard.WriteSiteBlock(on.Checked);
                        saved = true;
                        f.DialogResult = DialogResult.OK;
                    }
                    catch (Exception ex) { err.Text = "Couldn't save: " + ex.Message; }
                };
                f.Controls.AddRange(new Control[] { ok, cancel });
                f.AcceptButton = add;
                f.CancelButton = cancel;
                f.ShowDialog(owner);
                return saved;
            }
        }

        static Button Btn(string text, Color back, int x, int y, int w, Func<float, int> S)
        {
            var b = new Button { Text = text, BackColor = back, ForeColor = Color.White, FlatStyle = FlatStyle.Flat,
                Location = new Point(x, y), Size = new Size(w, S(34)), Cursor = Cursors.Hand, Font = new Font("Segoe UI Semibold", 9.5f) };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }
    }

    // Lists programs with a window open right now; returns { name, process, path } or null
    static class ProcessPicker
    {
        public static string[] Pick(IWin32Window owner)
        {
            Func<float, int> S = v => (int)Math.Round(v * MainForm.Scale);
            var rows = new List<string[]>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int self = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == self || p.MainWindowHandle == IntPtr.Zero || string.IsNullOrWhiteSpace(p.MainWindowTitle)) continue;
                    string path = null, name = null;
                    try { path = p.MainModule.FileName; name = p.MainModule.FileVersionInfo.FileDescription; } catch { }
                    if (Guard.WhyProtected(p.ProcessName, path) != null || !seen.Add(p.ProcessName)) continue;
                    if (string.IsNullOrWhiteSpace(name)) name = p.MainWindowTitle;
                    rows.Add(new[] { name.Trim(), p.ProcessName, path ?? "", p.MainWindowTitle });
                }
                catch { }
                finally { p.Dispose(); }
            }
            rows.Sort((a, b) => string.Compare(a[0], b[0], StringComparison.OrdinalIgnoreCase));

            using (var f = new Form())
            {
                f.Text = "Add a running app";
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.MaximizeBox = f.MinimizeBox = false;
                f.StartPosition = FormStartPosition.CenterParent;
                f.BackColor = Theme.Bg; f.ForeColor = Theme.Text;
                f.Font = new Font("Segoe UI", 9.5f);
                f.AutoScaleMode = AutoScaleMode.None;
                f.ClientSize = new Size(S(460), S(400));
                f.Controls.Add(new Label { Text = "Open the game first, then pick it here. Windows' own programs aren't listed.",
                    Location = new Point(S(16), S(12)), Size = new Size(S(428), S(36)), ForeColor = Theme.Muted, Font = new Font("Segoe UI", 9f) });
                var list = new ListBox { Location = new Point(S(16), S(50)), Size = new Size(S(428), S(290)), BackColor = Theme.Inset,
                    ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false, Font = new Font("Segoe UI", 10f) };
                foreach (var r in rows) list.Items.Add(r[0] + "      (" + r[1] + ".exe)");
                if (rows.Count == 0) list.Items.Add("No apps with an open window were found.");
                f.Controls.Add(list);
                var ok = new Button { Text = "Add", Location = new Point(S(256), S(352)), Size = new Size(S(90), S(34)), BackColor = Theme.Blue,
                    ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
                ok.FlatAppearance.BorderSize = 0;
                var cancel = new Button { Text = "Cancel", Location = new Point(S(354), S(352)), Size = new Size(S(90), S(34)), BackColor = Theme.Off,
                    ForeColor = Color.White, FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.Cancel };
                cancel.FlatAppearance.BorderSize = 0;
                string[] result = null;
                EventHandler accept = delegate
                {
                    if (rows.Count == 0 || list.SelectedIndex < 0) return;
                    result = rows[list.SelectedIndex];
                    f.DialogResult = DialogResult.OK;
                };
                ok.Click += accept;
                list.DoubleClick += accept;
                f.Controls.AddRange(new Control[] { ok, cancel });
                f.AcceptButton = ok; f.CancelButton = cancel;
                return f.ShowDialog(owner) == DialogResult.OK ? result : null;
            }
        }
    }
}
