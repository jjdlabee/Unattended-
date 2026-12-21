// PC Guard for Windows: one-file installer + control panel.
// Built with the C# compiler that ships with Windows (.NET Framework 4.x, C# 5): see build.ps1.
// The three guard scripts are embedded as resources and installed to %LOCALAPPDATA%\PCGuard.

using System;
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
[assembly: AssemblyDescription("Keeps your PC on and Roblox off")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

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
        static readonly string[] Scripts = { "roblox-guard.ps1", "install-guard.ps1", "enable-autolock.ps1" };

        public static string ConfigPath { get { return Path.Combine(Dir, "guard-config.json"); } }
        public static string LogPath { get { return Path.Combine(Dir, "guard-log.txt"); } }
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
                    "Alerts from " + Environment.MachineName + " are working. You'll get a ping here if someone opens Roblox.");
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

        Label topicLabel, statusLabel, blockState, lockState;
        Toggle blockToggle, lockToggle;
        NumericUpDown minutes;
        Button copyBtn, testBtn;
        LinkLabel changeLink;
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
            ClientSize = new Size(S(520), S(600));
            Icon = MakeIcon();

            // Header
            var shield = new PictureBox { Image = MakeShield(S(44)), Location = new Point(S(28), S(26)), Size = new Size(S(44), S(44)), BackColor = Theme.Bg };
            Controls.Add(shield);
            Controls.Add(MakeLabel("PC Guard", new Font("Segoe UI Semibold", 20f), Theme.Text, S(82), S(20), S(400), S(40), Theme.Bg));
            Controls.Add(MakeLabel("Keeps your PC on and Roblox off.", Font, Theme.Muted, S(84), S(56), S(400), S(22), Theme.Bg));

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
            var block = new Card { Location = new Point(S(24), S(326)), Size = new Size(S(472), S(104)) };
            Controls.Add(block);
            block.Controls.Add(MakeLabel("Roblox block", new Font("Segoe UI Semibold", 12f), Theme.Text, S(20), S(16), S(300), S(26), Theme.Card));
            blockState = MakeLabel("", new Font("Segoe UI Semibold", 8.5f), Theme.Muted, S(330), S(36), S(60), S(20), Theme.Card);
            blockState.TextAlign = ContentAlignment.MiddleRight;
            block.Controls.Add(blockState);
            block.Controls.Add(MakeLabel("Closes Roblox, shows a warning, pings your phone and locks the PC. Starts with Windows.",
                new Font("Segoe UI", 9f), Theme.Muted, S(20), S(46), S(320), S(44), Theme.Card));
            blockToggle = new Toggle { Location = new Point(S(396), S(34)), Size = new Size(S(56), S(30)) };
            blockToggle.Toggled += OnBlockToggle;
            block.Controls.Add(blockToggle);

            // Card: auto-lock
            var lck = new Card { Location = new Point(S(24), S(446)), Size = new Size(S(472), S(104)) };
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
            var logLink = MakeLink("Open log", S(28), S(566));
            logLink.LinkClicked += delegate { if (File.Exists(Guard.LogPath)) Process.Start("notepad.exe", "\"" + Guard.LogPath + "\""); else Flash("Nothing logged yet"); };
            Controls.Add(logLink);
            var uninstall = MakeLink("Uninstall", S(100), S(566));
            uninstall.LinkClicked += OnUninstall;
            Controls.Add(uninstall);
            statusLabel = MakeLabel("", new Font("Segoe UI", 9f), Theme.Muted, S(200), S(566), S(292), S(22), Theme.Bg);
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
            SetBusy(false, firstRun ? "Installed. Roblox block is on." : "");
            RefreshState();
            loading = false;
        }

        void RefreshState()
        {
            string topic = Guard.ReadTopic();
            topicLabel.Text = topic.Length > 0 ? topic : "(not set up)";
            blockToggle.Checked = Guard.BlockOn;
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
            blockToggle.Enabled = lockToggle.Enabled = minutes.Enabled = testBtn.Enabled = copyBtn.Enabled = changeLink.Enabled = !b;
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
            await Work(turnOn ? "Turning Roblox block on…" : "Turning Roblox block off…",
                () => Guard.RunScript("install-guard.ps1", turnOn ? "" : "-Uninstall"),
                turnOn ? "Roblox block is on" : "Roblox block is off");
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
                "This turns off the Roblox block and auto-lock, and removes PC Guard from this PC, including its log and your alert code.\n\nUninstall PC Guard?",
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
}
