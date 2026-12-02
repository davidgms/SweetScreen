// The window (Overview, Screens, TV and sound, Settings), the tray menu, and the logic that ties
// the TV input, the screens and the sound device together.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Serialization;
using Microsoft.Win32;

namespace SweetScreen
{
    public class MainForm : Form
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", AppName = "SweetScreen", Version = "0.5";
        static readonly string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName, "settings.xml");
        static readonly int[] ScaleOpts = { 0, 100, 125, 150, 175, 200, 225, 250 };

        Settings settings;
        List<Monitor> mons = new List<Monitor>();
        List<ModeItem> modes = new List<ModeItem>();
        HashSet<string> known = new HashSet<string>();
        NotifyIcon tray;
        Timer debounce, tvDebounce, audioRetry;
        bool allowShow, exiting, tipShown, loading;
        LgTv tv;
        bool pendingTvMain, tvWasConnected;
        string audioMainKey, audioTarget;
        int audioTries;
        DateTime tvLostAt = DateTime.Now;

        // What the window shows. UpdateState fills these, the painters draw them.
        string status = "", headline = "", reason = "", soundName = "", soundPill = "", rule = "", mainName = "";
        string tvState = "", tvShort = "", tvShows = "", tvShowsNote = "", navTvTitle = "";
        Color tvDot;
        string selKey;

        Panel nav;
        Panel[] pages;
        Btn[] navBtns;
        Painted navTv, head, sound, ruleText, autoLabel, statusLine, tvHead, tvNow, edHead, edSaved, sndLabels;
        DeviceTile tileA, tileB;
        Btn useA, useB, btnApply;
        Toggle tglAuto, tglMain, tglFollow, tglStart;
        Panel screenList;
        Combo cboRes, cboHz, cboAudioTv, cboAudioPc;
        Segmented segScale, segInput, segTheme;
        TextBox txtIp;
        Bitmap aboutIcon;
        readonly ToolStripRenderer trayRenderer = new TrayRenderer();

        class Choice
        {
            public string Text;
            public int A, B;
            public override string ToString() { return Text; }
        }

        public MainForm(bool startHidden)
        {
            allowShow = !startHidden;
            settings = LoadSettings();
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Pal.K = g.DpiX / 96f;
            Pal.Set(IsDark());
            BuildUi();
            CreateHandle();

            tray = new NotifyIcon { Icon = AppIcon(SystemInformation.SmallIconSize), Text = AppName, Visible = true, ContextMenuStrip = new ContextMenuStrip() };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };

            debounce = new Timer { Interval = 1500 };
            debounce.Tick += delegate { debounce.Stop(); OnDisplaysChanged(); };
            SystemEvents.DisplaySettingsChanged += delegate { BeginInvoke((MethodInvoker)delegate { debounce.Stop(); debounce.Start(); }); };
            SystemEvents.UserPreferenceChanged += delegate { if (settings.Theme == "system") BeginInvoke((MethodInvoker)ApplyTheme); };

            // Startup: apply saved resolution/scale to what is connected. Main display only changes on a new connection.
            var now = Monitors.List();
            known = new HashSet<string>(now.Select(m => m.Key));
            foreach (var m in now) { var p = Find(m.Key); if (p != null) Apply(p, m, false); }
            if (settings.TvMonitorKey == "")
            {
                // LG's EDID maker code is GSM. Remember the TV's key: once its screen is off it leaves the list.
                var lg = now.FirstOrDefault(m => m.Key.StartsWith("GSM"));
                if (lg != null) { settings.TvMonitorKey = lg.Key; SaveSettings(); }
            }
            if (!settings.AudioInit)
            {
                // First run: TV audio = the HDMI device named after the TV, other = the current default device.
                var devices = Audio.List();
                var tvName = settings.TvMonitorKey != "" ? (now.FirstOrDefault(m => m.Key == settings.TvMonitorKey) ?? new Monitor()).Name : null;
                var tvDev = tvName != null ? devices.FirstOrDefault(d => d.Name.IndexOf(tvName, StringComparison.OrdinalIgnoreCase) >= 0) : null;
                if (tvDev != null) settings.AudioTv = tvDev.Id;
                string def = Audio.DefaultId();
                if (def != "" && def != settings.AudioTv) settings.AudioPc = def;
                settings.AudioInit = true;
                SaveSettings();
                FillAudio();
            }
            audioRetry = new Timer { Interval = 1500 };
            audioRetry.Tick += delegate { TrySetAudio(); };
            SyncAudio();
            tvDebounce = new Timer { Interval = 1200 };
            tvDebounce.Tick += delegate { tvDebounce.Stop(); EvaluateTv(); };
            ApplyTheme();
            StartTv();
            RefreshUi();
        }

        // ---------- layout (design px, scaled by Pal.R / Pal.S) ----------

        static T Add<T>(Control parent, T c) where T : Control { parent.Controls.Add(c); return c; }

        static Painted Canvas(Control parent, Rectangle bounds, Action<Graphics> painter)
        {
            return Add(parent, new Painted { Bounds = bounds, Painter = painter });
        }

        // Title + one line of help, used for each setting row.
        static Painted Labeled(Control parent, Rectangle bounds, string title, string help)
        {
            return Canvas(parent, bounds, g =>
            {
                Ui.Text(g, title, Pal.BodyBold, Pal.Text, Pal.R(0, 0, 500, 22));
                Ui.Text(g, help, Pal.Small, Pal.Muted, Pal.R(0, 22, 500, 20));
            });
        }

        void BuildUi()
        {
            Text = AppName;
            Icon = AppIcon(Size.Empty);
            AutoScaleMode = AutoScaleMode.None; // sized by hand: WinForms auto-scale did not scale on the 200% TV
            Font = Pal.Body;
            ClientSize = new Size(Pal.S(880), Pal.S(528));
            FormBorderStyle = FormBorderStyle.FixedSingle; // fixed size, no resize
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;

            nav = Add(this, new Panel { Bounds = Pal.R(0, 0, 184, 528) });
            nav.Paint += (s, e) => { using (var b = new SolidBrush(Pal.Line)) e.Graphics.FillRectangle(b, nav.Width - Pal.S(1), 0, Pal.S(1), nav.Height); };
            string[] names = { "Overview", "Screens", "TV and sound", "Settings" }, icons = { "grid", "monitor", "tv", "sliders" };
            navBtns = new Btn[4];
            pages = new Panel[4];
            for (int i = 0; i < 4; i++)
            {
                int n = i;
                navBtns[i] = Add(nav, new Btn { Kind = BtnKind.Nav, Text = names[i], IconName = icons[i], Current = i == 0, Bounds = Pal.R(10, i < 3 ? 16 + 48 * i : 468, 164, 44) });
                navBtns[i].Click += delegate { ShowPage(n); };
                pages[i] = Add(this, new Panel { Bounds = Pal.R(212, 24, 640, 452), Visible = i == 0 });
            }
            navTv = Canvas(nav, Pal.R(10, 398, 164, 60), PaintNavTv);
            navTv.Cursor = Cursors.Hand;
            navTv.Click += delegate { ShowPage(2); };
            statusLine = Canvas(this, Pal.R(212, 492, 640, 22), g => Ui.Text(g, status, Pal.Small, Pal.Muted, statusLine.ClientRectangle));

            BuildOverview(pages[0]);
            BuildScreens(pages[1]);
            BuildTvSound(pages[2]);
            BuildSettings(pages[3]);
        }

        void BuildOverview(Panel p)
        {
            head = Canvas(p, Pal.R(0, 0, 640, 80), g =>
            {
                Ui.Text(g, "RIGHT NOW", Pal.Caption, Pal.Muted, Pal.R(0, 0, 640, 16));
                Ui.Text(g, headline, Pal.H1, Pal.Text, Pal.R(0, 16, 640, 38));
                Ui.Text(g, reason, Pal.Body, Pal.Muted, Pal.R(0, 56, 640, 22));
            });
            tileA = Add(p, new DeviceTile { Bounds = Pal.R(0, 92, 312, 176) });
            tileB = Add(p, new DeviceTile { Bounds = Pal.R(328, 92, 312, 176) });
            sound = Canvas(p, Pal.R(0, 284, 640, 64), g =>
            {
                Ui.Fill(g, sound.ClientRectangle, Pal.S(12), Pal.Panel, Pal.Line, Pal.S(1), 0, false);
                Ui.Icon(g, "sound", Pal.R(16, 21, 22, 22), Pal.AccentText);
                int pw = Ui.Width(soundPill, Pal.Small) + Pal.S(20);
                Ui.Text(g, "Sound", Pal.Small, Pal.Muted, Pal.R(52, 12, 400, 18));
                Ui.Text(g, soundName, Pal.BodyBold, Pal.Text, new Rectangle(Pal.S(52), Pal.S(30), sound.Width - pw - Pal.S(84), Pal.S(22)));
                Ui.Pill(g, soundPill, sound.Width - Pal.S(16) - pw, Pal.S(20), Pal.Small, Pal.Muted, Color.Transparent, Pal.Line);
            });
            useA = Add(p, new Btn { Bounds = Pal.R(0, 364, 160, 44) });
            useB = Add(p, new Btn { Bounds = Pal.R(172, 364, 160, 44) });
            foreach (var b in new[] { useA, useB }) b.Click += (s, e) => { var a = ((Control)s).Tag as Action; if (a != null) a(); };
            autoLabel = Canvas(p, Pal.R(420, 374, 164, 24), g => Ui.Text(g, "Auto switch", Pal.Mid, Pal.Muted, autoLabel.ClientRectangle, Ui.Line1 | TextFormatFlags.Right));
            tglAuto = Add(p, new Toggle { Bounds = Pal.R(596, 374, 44, 24), AccessibleName = "Auto switch" });
            tglAuto.Changed += delegate { SetAuto(tglAuto.Checked); };
            ruleText = Canvas(p, Pal.R(0, 418, 640, 34), g => Ui.Text(g, rule, Pal.Small, Pal.Muted, ruleText.ClientRectangle, Ui.Wrap));
        }

        void BuildScreens(Panel p)
        {
            Canvas(p, Pal.R(0, 0, 196, 16), g => Ui.Text(g, "YOUR SCREENS", Pal.Caption, Pal.Muted, Pal.R(0, 0, 196, 16)));
            screenList = Add(p, new Panel { Bounds = Pal.R(0, 24, 196, 428) });
            var ed = Add(p, new Card { Bounds = Pal.R(216, 0, 424, 452) });
            edHead = Canvas(ed, Pal.R(20, 16, 384, 54), g =>
            {
                var m = Sel();
                Ui.Text(g, m != null ? m.Name : "No screen", Pal.H2, Pal.Text, Pal.R(0, 0, 384, 30));
                Ui.Text(g, m != null ? m.Port + " · " + m.Width + "×" + m.Height + " · " + m.Hz + " Hz · scale " + (m.Scale > 0 ? m.Scale + "%" : "?") : "", Pal.Mid, Pal.Muted, Pal.R(0, 32, 384, 20));
            });
            Canvas(ed, Pal.R(20, 84, 384, 18), g =>
            {
                Ui.Text(g, "Resolution", Pal.Small, Pal.Muted, Pal.R(0, 0, 186, 18));
                Ui.Text(g, "Refresh rate", Pal.Small, Pal.Muted, Pal.R(198, 0, 186, 18));
            });
            cboRes = Add(ed, new Combo { Location = new Point(Pal.S(20), Pal.S(104)), Width = Pal.S(186), AccessibleName = "Resolution" });
            cboHz = Add(ed, new Combo { Location = new Point(Pal.S(218), Pal.S(104)), Width = Pal.S(186), AccessibleName = "Refresh rate" });
            cboRes.SelectedIndexChanged += delegate { if (loading) return; var hz = cboHz.SelectedItem as Choice; FillHz(hz != null ? hz.A : 0); SaveEditor(); };
            cboHz.SelectedIndexChanged += delegate { SaveEditor(); };
            Canvas(ed, Pal.R(20, 156, 384, 18), g => Ui.Text(g, "Scale (text and app size)", Pal.Small, Pal.Muted, Pal.R(0, 0, 384, 18)));
            segScale = Add(ed, new Segmented { Bounds = Pal.R(20, 176, 384, 40), Items = ScaleOpts.Select(v => v == 0 ? "Keep" : v + "%").ToArray(), AccessibleName = "Scale" });
            segScale.Changed += delegate { SaveEditor(); };
            Labeled(ed, Pal.R(20, 236, 320, 44), "Make main when it connects", "For screens you plug in. The TV link decides for the TV.");
            tglMain = Add(ed, new Toggle { Bounds = Pal.R(360, 246, 44, 24), AccessibleName = "Make main when it connects" });
            tglMain.Changed += delegate { SaveEditor(); };
            Canvas(ed, Pal.R(20, 372, 384, 1), g => { using (var b = new SolidBrush(Pal.Line)) g.FillRectangle(b, 0, 0, Pal.S(384), Pal.S(1)); });
            edSaved = Canvas(ed, Pal.R(20, 384, 260, 40), g =>
            {
                Ui.Icon(g, "check", Pal.R(0, 12, 16, 16), Pal.Ok);
                Ui.Text(g, "Saved. Applies on connect and at start.", Pal.Small, Pal.Muted, Pal.R(24, 0, 236, 40));
            });
            btnApply = Add(ed, new Btn { Kind = BtnKind.Outline, Text = "Apply now", Bounds = Pal.R(292, 384, 112, 40) });
            btnApply.Click += delegate { var m = Sel(); if (m != null) { Status(m.Name + ": " + Apply(EditorProfile(m), m, false) + "."); RefreshUi(); } };
        }

        void BuildTvSound(Panel p)
        {
            var tvCard = Add(p, new Card { Bounds = Pal.R(0, 0, 640, 184) });
            tvHead = Canvas(tvCard, Pal.R(20, 16, 600, 28), g =>
            {
                Ui.Text(g, "TV link", Pal.H3, Pal.Text, Pal.R(0, 0, 300, 28));
                int w = Ui.Width(tvState, Pal.SmallBold), x = tvHead.Width - w - Pal.S(4);
                Ui.Text(g, tvState, Pal.SmallBold, Pal.Text, new Rectangle(x, 0, w + Pal.S(4), Pal.S(28)));
                using (var b = new SolidBrush(tvDot)) g.FillEllipse(b, x - Pal.S(14), Pal.S(10), Pal.S(8), Pal.S(8));
            });
            Canvas(tvCard, Pal.R(20, 54, 600, 18), g =>
            {
                Ui.Text(g, "TV address", Pal.Small, Pal.Muted, Pal.R(0, 0, 150, 18));
                Ui.Text(g, "The PC is plugged into", Pal.Small, Pal.Muted, Pal.R(166, 0, 300, 18));
            });
            var ipField = Add(tvCard, new Card { RaisedFill = true, Radius = 6, Bounds = Pal.R(20, 74, 150, 38) });
            txtIp = Add(ipField, new TextBox { BorderStyle = BorderStyle.None, Font = Pal.Body, Text = settings.TvIp, AccessibleName = "TV address" });
            txtIp.Bounds = new Rectangle(Pal.S(10), (ipField.Height - txtIp.PreferredHeight) / 2, ipField.Width - Pal.S(20), txtIp.PreferredHeight);
            txtIp.Leave += delegate { ConnectIp(); };
            txtIp.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ConnectIp(); } };
            segInput = Add(tvCard, new Segmented { Bounds = Pal.R(186, 74, 434, 38), Items = new[] { "HDMI 1", "HDMI 2", "HDMI 3", "HDMI 4" }, AccessibleName = "The PC is plugged into" });
            segInput.Selected = Math.Max(0, Math.Min(3, settings.TvInput - 1));
            segInput.Changed += delegate { settings.TvInput = segInput.Selected + 1; SaveSettings(); OnTvChanged(); };
            tvNow = Canvas(tvCard, Pal.R(20, 126, 600, 40), g =>
            {
                Ui.Fill(g, tvNow.ClientRectangle, Pal.S(8), Pal.Raised, Color.Empty, 0, 0, false);
                Ui.Text(g, "The TV shows now", Pal.Small, Pal.Muted, Pal.R(12, 0, 120, 40));
                Ui.Text(g, tvShows, Pal.BodyBold, Pal.Text, Pal.R(134, 0, 190, 40));
                Ui.Text(g, tvShowsNote, Pal.Small, Pal.Muted, Pal.R(324, 0, 264, 40), Ui.Line1 | TextFormatFlags.Right);
            });

            var snd = Add(p, new Card { Bounds = Pal.R(0, 200, 640, 164) });
            Canvas(snd, Pal.R(20, 16, 544, 28), g =>
            {
                Ui.Text(g, "Sound", Pal.H3, Pal.Text, Pal.R(0, 0, 200, 28));
                Ui.Text(g, "Follow the main screen", Pal.Mid, Pal.Muted, Pal.R(200, 0, 344, 28), Ui.Line1 | TextFormatFlags.Right);
            });
            tglFollow = Add(snd, new Toggle { Bounds = Pal.R(576, 18, 44, 24), Checked = settings.AudioFollow, AccessibleName = "Follow the main screen" });
            tglFollow.Changed += delegate
            {
                settings.AudioFollow = tglFollow.Checked;
                SaveSettings();
                audioMainKey = null; // switch now if needed
                SyncAudio();
                UpdateState();
            };
            sndLabels = Canvas(snd, Pal.R(20, 56, 600, 18), g =>
            {
                var c = settings.AudioFollow ? Pal.Muted : Pal.Disabled;
                Ui.Text(g, "When the TV is main", Pal.Small, c, Pal.R(0, 0, 294, 18));
                Ui.Text(g, "When the monitor is main", Pal.Small, c, Pal.R(306, 0, 294, 18));
            });
            cboAudioTv = Add(snd, new Combo { Location = new Point(Pal.S(20), Pal.S(76)), Width = Pal.S(294), AccessibleName = "Sound when the TV is main" });
            cboAudioPc = Add(snd, new Combo { Location = new Point(Pal.S(326), Pal.S(76)), Width = Pal.S(294), AccessibleName = "Sound when the monitor is main" });
            FillAudio();
            cboAudioTv.SelectedIndexChanged += delegate { if (!loading) { settings.AudioTv = ((AudioDevice)cboAudioTv.SelectedItem).Id; SaveSettings(); UpdateState(); } };
            cboAudioPc.SelectedIndexChanged += delegate { if (!loading) { settings.AudioPc = ((AudioDevice)cboAudioPc.SelectedItem).Id; SaveSettings(); UpdateState(); } };
            Canvas(snd, Pal.R(20, 124, 600, 24), g => Ui.Text(g, "If you pick a sound device yourself, SweetScreen keeps it until the main screen changes.", Pal.Small, Pal.Muted, Pal.R(0, 0, 600, 24)));
        }

        void BuildSettings(Panel p)
        {
            Canvas(p, Pal.R(0, 0, 640, 32), g => Ui.Text(g, "Settings", Pal.H2, Pal.Text, Pal.R(0, 0, 640, 32)));
            var card = Add(p, new Card { Bounds = Pal.R(0, 44, 640, 153) });
            Labeled(card, Pal.R(20, 16, 290, 44), "Theme", "System follows the Windows light or dark setting.");
            segTheme = Add(card, new Segmented { Bounds = Pal.R(320, 20, 300, 36), Items = new[] { "System", "Light", "Dark" }, AccessibleName = "Theme" });
            segTheme.Selected = Math.Max(0, Array.IndexOf(new[] { "system", "light", "dark" }, settings.Theme));
            segTheme.Changed += delegate { settings.Theme = new[] { "system", "light", "dark" }[segTheme.Selected]; SaveSettings(); ApplyTheme(); };
            Canvas(card, Pal.R(1, 76, 638, 1), g => { using (var b = new SolidBrush(Pal.Line)) g.FillRectangle(b, 0, 0, Pal.S(638), Pal.S(1)); });
            Labeled(card, Pal.R(20, 92, 500, 44), "Start with Windows", "Starts in the tray. The auto switch works from the first second.");
            tglStart = Add(card, new Toggle { Bounds = Pal.R(576, 102, 44, 24), AccessibleName = "Start with Windows" });
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) tglStart.Checked = k != null && k.GetValue(AppName) != null;
            tglStart.Changed += delegate { SetStartup(tglStart.Checked); };

            var about = Add(p, new Card { Bounds = Pal.R(0, 211, 640, 72) });
            aboutIcon = AppIcon(new Size(Pal.S(40), Pal.S(40))).ToBitmap();
            Canvas(about, Pal.R(16, 2, 470, 68), g =>
            {
                g.DrawImage(aboutIcon, Pal.R(0, 14, 40, 40));
                Ui.Text(g, AppName + " " + Version, Pal.Title, Pal.Text, Pal.R(54, 12, 416, 22));
                Ui.Text(g, "Settings file: " + settingsPath, Pal.Small, Pal.Muted, Pal.R(54, 36, 416, 18), Ui.Line1 | TextFormatFlags.PathEllipsis);
            });
            var open = Add(about, new Btn { Kind = BtnKind.Outline, Text = "Open folder", Bounds = Pal.R(504, 16, 120, 40) });
            open.Click += delegate { Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)); Process.Start("explorer.exe", Path.GetDirectoryName(settingsPath)); };
        }

        public void ShowPage(int n)
        {
            for (int i = 0; i < pages.Length; i++) { pages[i].Visible = i == n; navBtns[i].Current = i == n; navBtns[i].Invalidate(); }
        }

        void PaintNavTv(Graphics g)
        {
            Ui.Fill(g, navTv.ClientRectangle, Pal.S(8), Color.Transparent, Pal.Line, Pal.S(1), 0, false);
            using (var b = new SolidBrush(tvDot)) g.FillEllipse(b, Pal.S(12), Pal.S(17), Pal.S(8), Pal.S(8));
            Ui.Text(g, navTvTitle, Pal.SmallBold, Pal.Text, Pal.R(26, 10, 132, 22));
            Ui.Text(g, settings.TvIp == "" ? "Set it in TV and sound" : settings.TvIp, Pal.Small, Pal.Muted, Pal.R(12, 32, 146, 18));
        }

        // ---------- window state ----------

        Monitor Sel() { return mons.FirstOrDefault(m => m.Key == selKey); }

        bool IsTv(Monitor m) { return m != null && settings.TvMonitorKey != "" && m.Key == settings.TvMonitorKey; }

        string TvLabel() { return settings.TvName != "" ? settings.TvName : "TV"; }

        // Short name for buttons: "TV" and "monitor" when there is one of each, else the screen's name.
        string Nick(Monitor m)
        {
            if (m == null || IsTv(m)) return "TV";
            return settings.TvMonitorKey != "" && mons.Count(x => !IsTv(x)) == 1 ? "monitor" : m.Name;
        }

        static string Cap(string s) { return s == "" ? s : char.ToUpper(s[0]) + s.Substring(1); }

        // "Headphones (H848 USB Gaming Headset)" -> "H848 USB Gaming Headset"
        static string ShortDevice(string name)
        {
            int a = name.IndexOf('('), b = name.LastIndexOf(')');
            return a >= 0 && b > a + 1 ? name.Substring(a + 1, b - a - 1) : name;
        }

        static readonly Dictionary<string, string> Apps = new Dictionary<string, string> {
            { "netflix", "Netflix" }, { "amazon", "Prime Video" }, { "youtube.leanback.v4", "YouTube" }, { "com.disney.disneyplus-prod", "Disney+" },
            { "spotify-beehive", "Spotify" }, { "com.webos.app.livetv", "Live TV" }, { "com.webos.app.home", "the home screen" },
            { "com.webos.app.browser", "the web browser" }, { "com.webos.app.discovery", "LG Content Store" } };

        static string AppLabel(string id)
        {
            if (id == "") return "the home screen";
            if (id.StartsWith("com.webos.app.hdmi")) return "HDMI " + id.Substring(18);
            string v;
            if (Apps.TryGetValue(id, out v)) return v;
            return Cap(id.Split('.').Last());
        }

        // Works out every text and tile from the screens, the TV link and the sound device, then repaints.
        void UpdateState()
        {
            var main = mons.FirstOrDefault(m => m.Primary);
            bool tvKnown = settings.TvMonitorKey != "";
            var tvMon = mons.FirstOrDefault(IsTv);
            if (tvMon != null && tvMon.Name != settings.TvName) { settings.TvName = tvMon.Name; SaveSettings(); }
            var others = mons.Where(m => !IsTv(m)).ToList();
            mainName = main != null ? Cap(Nick(main)) : "None";
            headline = main != null ? mainName + " is your main screen" : "No screen found";

            bool linked = tv != null && tv.Connected, on = linked && TvPoweredOn();
            bool onPc = on && tv.AppId == TvInputApp();
            string app = on ? AppLabel(tv.AppId) : "";
            string hdmi = "HDMI " + settings.TvInput;
            tvShows = !linked ? "Unknown" : !on ? "Nothing (TV is off)" : onPc ? hdmi + " (the PC)" : Cap(app);
            tvShowsNote = !on ? "" : !settings.TvAuto ? "Auto switch is paused" : onPc ? hdmi + ", so the TV is main" : "Not " + hdmi + ", so the " + (others.Count == 1 ? "monitor" : "other screen") + " is main";
            if (settings.TvIp == "")
            {
                tvState = "Not linked"; navTvTitle = "No TV linked"; tvDot = Pal.Off; tvShort = "not linked";
                reason = tvKnown ? "Link the TV in TV and sound to switch screens by TV input." : "";
            }
            else if (linked && !on) { tvState = "Paired, TV is off"; navTvTitle = "TV is off"; tvDot = Pal.Off; tvShort = "off"; reason = "The TV is off."; }
            else if (linked)
            {
                tvState = "Paired with " + TvLabel(); navTvTitle = "TV linked"; tvDot = Pal.Ok;
                tvShort = onPc ? "shows the PC" : app + (tvMon == null ? " · screen off" : "");
                reason = onPc ? "The TV shows the PC on " + hdmi + "." : "The TV shows " + app + (settings.TvAuto && tvMon == null ? ", so SweetScreen turned its screen off." : ".");
            }
            else if (tv != null && tv.WaitingForPairing)
            {
                tvState = "Accept the prompt on the TV"; navTvTitle = "Accept on the TV"; tvDot = Pal.Orange; tvShort = "waiting for pairing";
                reason = "Accept the connection prompt on the TV with the remote.";
            }
            else
            {
                tvState = tv != null && tv.LastError != "" ? "Not connected" : "Connecting..."; navTvTitle = tvState == "Connecting..." ? "Connecting to TV" : "TV not connected"; tvDot = Pal.Off; tvShort = "not connected";
                reason = "The TV link is not connected. SweetScreen tries again by itself.";
            }

            // Overview tiles: the TV and the monitor. ponytail: two tiles; a third screen is in Screens and the tray menu.
            Monitor a = tvKnown ? tvMon : others.FirstOrDefault();
            Monitor b = tvKnown ? (others.FirstOrDefault(m => m.Primary) ?? others.FirstOrDefault()) : others.Skip(1).FirstOrDefault();
            SetTile(tileA, a, tvKnown, linked ? (on ? (onPc ? "Showing the PC" : "Showing " + app) : "TV is off") : "");
            SetTile(tileB, b, false, "");
            // Read our own flags, not Control.Visible: it reads false while the window is hidden (tray start).
            bool showA = tvKnown || a != null, showB = b != null;
            tileA.Visible = showA;
            tileB.Visible = showB;

            // Buttons: the screen that is not main first, as the orange action.
            var picks = new List<Tuple<Monitor, bool>>();
            if (showA) picks.Add(Tuple.Create(a, tvKnown));
            if (showB) picks.Add(Tuple.Create(b, false));
            picks = picks.OrderBy(x => x.Item1 != null && x.Item1.Primary).ToList();
            var btns = new[] { useA, useB };
            int left = 0;
            for (int i = 0; i < 2; i++)
            {
                btns[i].Visible = i < picks.Count;
                if (i >= picks.Count) continue;
                var m = picks[i].Item1;
                bool isTv = picks[i].Item2, isMain = m != null && m.Primary;
                btns[i].Kind = BtnKind.Primary;
                btns[i].Enabled = !isMain;
                btns[i].Text = isMain ? Cap(Nick(m)) + " is main" : "Use " + Nick(m) + " now";
                btns[i].Tag = isTv ? (Action)UseTv : delegate { MakeMain(m); };
                btns[i].Width = Ui.Width(btns[i].Text, Pal.BodyBold) + Pal.S(48);
                btns[i].Left = left;
                left = btns[i].Right + Pal.S(12);
                btns[i].Invalidate();
            }

            var devs = Audio.List();
            string def = Audio.DefaultId();
            var cur = devs.FirstOrDefault(d => d.Id == def);
            soundName = cur != null ? ShortDevice(cur.Name) : "No sound device";
            soundPill = settings.AudioFollow ? "Follows the main screen" : "Does not follow";
            Func<string, string> devName = id => { var d = devs.FirstOrDefault(x => x.Id == id); return d != null ? ShortDevice(d.Name) : ""; };
            string tvSnd = settings.AudioFollow ? devName(settings.AudioTv) : "", pcSnd = settings.AudioFollow ? devName(settings.AudioPc) : "";
            rule = settings.TvIp == "" ? ""
                : !settings.TvAuto ? "Auto switch is paused. Screens and sound stay as they are."
                : "TV shows " + hdmi + ": TV is main" + (tvSnd != "" ? " and plays sound" : "") + ". Anything else: TV screen off, monitor is main" + (pcSnd != "" ? ", " + pcSnd + " plays sound" : "") + ".";
            autoLabel.Visible = tglAuto.Visible = ruleText.Visible = settings.TvIp != "";
            tglAuto.Checked = settings.TvAuto;
            cboAudioTv.Enabled = cboAudioPc.Enabled = settings.AudioFollow;

            foreach (Control c in new Control[] { head, tileA, tileB, sound, ruleText, navTv, tvHead, tvNow, sndLabels, edHead }) c.Invalidate();
            string tip = AppName + ": " + mainName + " is main";
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            BuildTrayMenu();
        }

        void SetTile(DeviceTile t, Monitor m, bool isTv, string pill)
        {
            t.Tv = isTv;
            t.Off = m == null;
            t.Main = m != null && m.Primary;
            t.Title = m != null ? m.Name : TvLabel();
            t.Line1 = m != null ? m.Width + "×" + m.Height + " · " + m.Hz + " Hz" : "Screen off";
            t.Line2 = m != null ? m.Port + " · scale " + (m.Scale > 0 ? m.Scale + "%" : "?") : "";
            t.Pill = pill;
        }

        void RefreshUi()
        {
            mons = Monitors.List();
            if (Sel() == null) selKey = mons.Count > 0 ? (mons.FirstOrDefault(m => m.Primary) ?? mons[0]).Key : null;
            screenList.SuspendLayout();
            foreach (Control c in screenList.Controls.Cast<Control>().ToList()) c.Dispose();
            for (int i = 0; i < mons.Count; i++)
            {
                var m = mons[i];
                var b = Add(screenList, new ScreenBtn
                {
                    Text = m.Name, Main = m.Primary, Current = m.Key == selKey, Bounds = Pal.R(0, 74 * i, 196, 64),
                    Meta = (IsTv(m) ? "TV · " : "") + m.Port + " · " + m.Width + "×" + m.Height,
                    AccessibleName = m.Name + (m.Primary ? ", main screen" : "")
                });
                b.Click += delegate
                {
                    selKey = m.Key;
                    foreach (ScreenBtn x in screenList.Controls) { x.Current = x == b; x.Invalidate(); }
                    LoadEditor();
                };
            }
            screenList.ResumeLayout();
            LoadEditor();
            UpdateState();
        }

        void LoadEditor()
        {
            var m = Sel();
            foreach (Control c in new Control[] { cboRes, cboHz, segScale, tglMain, btnApply }) c.Enabled = m != null;
            edHead.Invalidate();
            if (m == null) return;
            loading = true;
            var p = Find(m.Key);
            modes = Monitors.Modes(m.Gdi);
            cboRes.Items.Clear();
            cboRes.Items.Add(new Choice { Text = "Keep as it is" });
            cboRes.SelectedIndex = 0;
            foreach (var r in modes.Select(x => new { x.W, x.H }).Distinct())
            {
                int i = cboRes.Items.Add(new Choice { Text = r.W + " × " + r.H, A = r.W, B = r.H });
                if (p != null && p.Width == r.W && p.Height == r.H) cboRes.SelectedIndex = i;
            }
            FillHz(p != null ? p.Hz : 0);
            int s = Array.IndexOf(ScaleOpts, p != null ? p.Scale : 0);
            segScale.Selected = s < 0 ? 0 : s;
            tglMain.Checked = p != null && p.MakeMain;
            loading = false;
        }

        void FillHz(int want)
        {
            bool was = loading;
            loading = true;
            var res = cboRes.SelectedItem as Choice;
            cboHz.Items.Clear();
            cboHz.Items.Add(new Choice { Text = "Keep as it is" });
            cboHz.SelectedIndex = 0;
            if (res != null && res.A > 0)
                foreach (var hz in modes.Where(x => x.W == res.A && x.H == res.B).Select(x => x.Hz).Distinct())
                {
                    int i = cboHz.Items.Add(new Choice { Text = hz + " Hz", A = hz });
                    if (hz == want) cboHz.SelectedIndex = i;
                }
            cboHz.Enabled = res != null && res.A > 0;
            loading = was;
        }

        Profile EditorProfile(Monitor m)
        {
            var res = cboRes.SelectedItem as Choice ?? new Choice();
            var hz = cboHz.SelectedItem as Choice ?? new Choice();
            return new Profile { Key = m.Key, Name = m.Name, Width = res.A, Height = res.B, Hz = res.A > 0 ? hz.A : 0, Scale = ScaleOpts[Math.Max(0, segScale.Selected)], MakeMain = tglMain.Checked };
        }

        // Every change saves at once. A profile that changes nothing is removed.
        void SaveEditor()
        {
            if (loading) return;
            var m = Sel();
            if (m == null) return;
            var p = EditorProfile(m);
            settings.Profiles.RemoveAll(x => x.Key == m.Key);
            if (p.Width > 0 || p.Scale > 0 || p.MakeMain) settings.Profiles.Add(p);
            SaveSettings();
            Status("Saved for " + m.Name + ". Click Apply now to use it now.");
        }

        void Status(string text) { status = text; statusLine.Invalidate(); }

        // ---------- actions ----------

        void UseTv()
        {
            bool asked = tv != null && tv.Connected && tv.Launch(TvInputApp());
            if (!asked && settings.TvAuto) SetAuto(false); // without the TV link, auto switch would turn the screen off again
            var tvMon = mons.FirstOrDefault(IsTv);
            if (tvMon == null)
            {
                pendingTvMain = true;
                int r = Monitors.EnableExtend();
                Status(r != 0 ? "Could not turn the TV screen on (code " + r + ")." : asked ? "Asked the TV to show HDMI " + settings.TvInput + ". Turning the TV screen on." : "Turning the TV screen on.");
            }
            else if (!tvMon.Primary) MakeMain(tvMon);
        }

        void SetAuto(bool on)
        {
            settings.TvAuto = on;
            SaveSettings();
            Status(on ? "Auto switch is on." : "Auto switch is paused.");
            if (on) OnTvChanged(); else UpdateState();
        }

        void ConnectIp()
        {
            string ip = txtIp.Text.Trim();
            if (ip == settings.TvIp) return;
            settings.TvKey = ""; // a different TV needs its own pairing
            settings.TvIp = ip;
            SaveSettings();
            StartTv();
        }

        void MakeMain(Monitor m)
        {
            int r = Monitors.SetPrimary(m);
            Status(r == 0 ? m.Name + " is now the main screen." : "Could not change the main screen (code " + r + ").");
            RefreshUi();
        }

        void BuildTrayMenu()
        {
            var menu = tray.ContextMenuStrip;
            menu.Renderer = trayRenderer;
            menu.Font = Pal.Mid;
            menu.Items.Clear();
            Action<string> info = t => menu.Items.Add(new ToolStripMenuItem(t) { Enabled = false });
            info("Main screen: " + mainName);
            if (settings.TvIp != "") info("TV: " + tvShort);
            info("Sound: " + soundName);
            menu.Items.Add(new ToolStripSeparator());
            var tvMon = mons.FirstOrDefault(IsTv);
            if (settings.TvMonitorKey != "" && (tvMon == null || !tvMon.Primary)) AddTray(menu, "Use TV now", UseTv);
            foreach (var m in mons.Where(x => !x.Primary && !IsTv(x))) { var mm = m; AddTray(menu, "Use " + Nick(m) + " now", delegate { MakeMain(mm); }); }
            if (settings.TvIp != "")
            {
                var pause = new ToolStripMenuItem("Pause auto switch") { Checked = !settings.TvAuto };
                pause.Click += delegate { SetAuto(!settings.TvAuto); };
                menu.Items.Add(pause);
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Open SweetScreen", null, delegate { ShowWindow(); });
            menu.Items.Add("Quit", null, delegate { exiting = true; if (tv != null) tv.Stop(); Application.Exit(); });
        }

        static void AddTray(ContextMenuStrip menu, string text, Action a)
        {
            var it = new ToolStripMenuItem(text) { Tag = "primary" };
            it.Click += delegate { a(); };
            menu.Items.Add(it);
        }

        // ---------- logic ----------

        void OnDisplaysChanged()
        {
            var now = Monitors.TryList();
            if (now == null) { debounce.Start(); return; } // Windows busy mid-change: try again, keep "known" as it is
            var added = now.Where(m => !known.Contains(m.Key)).ToList();
            known = new HashSet<string>(now.Select(m => m.Key));
            var notes = new List<string>();
            foreach (var m in added)
            {
                var p = Find(m.Key);
                notes.Add("Connected: " + m.Name + (p != null ? " - " + Apply(p, m, true) : ""));
            }
            if (pendingTvMain)
            {
                var tvMon = now.FirstOrDefault(IsTv);
                if (tvMon != null)
                {
                    pendingTvMain = false;
                    if (!tvMon.Primary) notes.Add("TV made main: " + (Monitors.SetPrimary(tvMon) == 0 ? "ok" : "failed"));
                }
            }
            if (notes.Count > 0) Status(string.Join("  |  ", notes));
            SyncAudio();
            RefreshUi();
        }

        // ---------- audio ----------

        void FillAudio()
        {
            if (cboAudioTv == null) return;
            bool was = loading;
            loading = true;
            var devices = Audio.List();
            foreach (var pair in new[] { Tuple.Create(cboAudioTv, settings.AudioTv), Tuple.Create(cboAudioPc, settings.AudioPc) })
            {
                var c = pair.Item1;
                string saved = pair.Item2;
                c.Items.Clear();
                c.Items.Add(new AudioDevice { Id = "", Name = "Don't change" });
                foreach (var d in devices) c.Items.Add(d);
                if (saved != "" && !devices.Exists(d => d.Id == saved))
                    c.Items.Add(new AudioDevice { Id = saved, Name = "Saved device (off now)" });
                for (int i = 0; i < c.Items.Count; i++)
                    if (((AudioDevice)c.Items[i]).Id == saved) c.SelectedIndex = i;
            }
            loading = was;
        }

        // When the main display changes, switch the default sound device. Only on a change, so manual picks stay.
        void SyncAudio()
        {
            if (!settings.AudioFollow) return;
            var main = Monitors.List().FirstOrDefault(m => m.Primary);
            string key = main != null ? main.Key : "";
            if (key == audioMainKey) return;
            audioMainKey = key;
            bool tvMain = key != "" && key == settings.TvMonitorKey;
            audioTarget = tvMain ? settings.AudioTv : settings.AudioPc;
            audioTries = 0;
            audioRetry.Stop();
            if (audioTarget != "") TrySetAudio();
        }

        // The TV's HDMI sound device appears a few seconds after its screen turns on, so retry for about 15 s.
        void TrySetAudio()
        {
            audioRetry.Stop();
            if (Audio.DefaultId() == audioTarget || Audio.SetDefault(audioTarget)) { FillAudio(); UpdateState(); return; }
            if (++audioTries < 10) audioRetry.Start();
            else Status("Could not switch the sound device: it is not connected.");
        }

        // ---------- LG TV ----------

        void StartTv()
        {
            if (tv != null) tv.Stop();
            tv = null;
            tvWasConnected = false;
            tvLostAt = DateTime.Now;
            if (settings.TvIp != "")
            {
                var t = new LgTv(settings.TvIp, settings.TvKey);
                t.Changed = () => { if (IsHandleCreated) BeginInvoke((MethodInvoker)delegate { if (t == tv) OnTvChanged(); }); };
                t.KeySaved = key => { if (IsHandleCreated) BeginInvoke((MethodInvoker)delegate { settings.TvKey = key; SaveSettings(); }); };
                tv = t;
                t.Start();
            }
            if (head != null && tray != null) UpdateState();
        }

        string TvInputApp() { return "com.webos.app.hdmi" + settings.TvInput; }

        bool TvPoweredOn() { return tv.Power == "" || tv.Power == "Active"; }

        void OnTvChanged()
        {
            if (tv == null) { UpdateState(); return; }
            if (tvWasConnected && !tv.Connected) tvLostAt = DateTime.Now;
            tvWasConnected = tv.Connected;
            UpdateState();
            tvDebounce.Stop();
            tvDebounce.Start(); // wait a moment: the TV passes through menus when you switch inputs
        }

        // TV on the PC input: TV screen on (Extend) and main. Anything else: TV screen off, monitor main.
        void EvaluateTv()
        {
            if (tv == null || !settings.TvAuto || settings.TvMonitorKey == "") return;
            bool onPc;
            if (tv.Connected) onPc = TvPoweredOn() && tv.AppId == TvInputApp();
            else if ((DateTime.Now - tvLostAt).TotalSeconds < 10) { tvDebounce.Start(); return; } // short network drop: wait
            else onPc = false;

            var now = Monitors.TryList();
            if (now == null) { tvDebounce.Start(); return; }
            var tvMon = now.FirstOrDefault(IsTv);
            if (onPc)
            {
                if (tvMon == null)
                {
                    pendingTvMain = true;
                    int r = Monitors.EnableExtend();
                    Status(r == 0 ? "TV shows the PC: TV screen turned on." : "Could not turn the TV screen on (code " + r + ").");
                }
                else if (!tvMon.Primary) MakeMain(tvMon);
            }
            else if (tvMon != null)
            {
                var other = now.FirstOrDefault(m => !IsTv(m));
                if (other == null) return; // never turn off the last screen
                pendingTvMain = false;
                if (tvMon.Primary) Monitors.SetPrimary(other);
                int r = Monitors.Disable(tvMon);
                Status(r == 0 ? "TV does not show the PC: TV screen turned off, " + other.Name + " is main." : "Could not turn the TV screen off (code " + r + ").");
            }
        }

        string Apply(Profile p, Monitor m, bool allowMain)
        {
            // Order: main display, then resolution, then scale (a resolution change moves the "recommended" scale).
            var done = new List<string>();
            if (allowMain && p.MakeMain && !m.Primary)
            {
                int r = Monitors.SetPrimary(m);
                done.Add(r == 0 ? "made main display" : "make main failed (" + r + ")");
            }
            bool modeChanged = false;
            if (p.Width > 0 && (p.Width != m.Width || p.Height != m.Height || (p.Hz > 0 && p.Hz != m.Hz)))
            {
                int r = Monitors.SetMode(m.Gdi, p.Width, p.Height, p.Hz);
                modeChanged = r == 0;
                done.Add(r == 0 ? "resolution set" : "resolution failed (" + r + ")");
            }
            if (p.Scale > 0 && (modeChanged || p.Scale != m.Scale))
                done.Add(Monitors.SetScale(m, p.Scale) ? "scale set" : "scale failed (not allowed on this monitor)");
            return done.Count > 0 ? string.Join(", ", done) : "nothing to change";
        }

        Profile Find(string key) { return settings.Profiles.FirstOrDefault(p => p.Key == key); }

        void SetStartup(bool on)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (on) k.SetValue(AppName, "\"" + Application.ExecutablePath + "\" --tray");
                else k.DeleteValue(AppName, false);
            }
        }

        // Icon embedded in the exe (build.cmd /resource). Size.Empty = default size.
        static Icon AppIcon(Size size)
        {
            using (var st = typeof(MainForm).Assembly.GetManifestResourceStream("SweetScreen.ico"))
                return st == null ? SystemIcons.Application : size.IsEmpty ? new Icon(st) : new Icon(st, size);
        }

        public static Settings LoadSettings()
        {
            // Settings from before the rename (DisplayProfiles) move over once.
            string old = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(settingsPath)), "DisplayProfiles", "settings.xml");
            if (!File.Exists(settingsPath) && File.Exists(old)) { Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)); File.Copy(old, settingsPath); }
            try { using (var f = File.OpenRead(settingsPath)) return (Settings)new XmlSerializer(typeof(Settings)).Deserialize(f); }
            catch { return new Settings(); }
        }

        void SaveSettings() { SaveTo(settings); }

        public static void SaveTo(Settings s)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
            using (var f = File.Create(settingsPath)) new XmlSerializer(typeof(Settings)).Serialize(f, s);
        }

        // ---------- theme ----------

        static bool SystemIsDark()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                return k != null && Equals(k.GetValue("AppsUseLightTheme"), 0);
        }

        bool IsDark() { return settings.Theme == "dark" || (settings.Theme == "system" && SystemIsDark()); }

        static int ColorRef(Color c) { return c.R | c.G << 8 | c.B << 16; }

        void ApplyTheme()
        {
            Pal.Set(IsDark());
            BackColor = Pal.Bg;
            nav.BackColor = Pal.Panel;
            Recolor(this);
            int v = Pal.Dark ? 1 : 0, cap = ColorRef(Pal.Panel), txt = ColorRef(Pal.Muted);
            Native.DwmSetWindowAttribute(Handle, 20, ref v, 4);   // dark title bar
            Native.DwmSetWindowAttribute(Handle, 35, ref cap, 4); // title bar color (Windows 11)
            Native.DwmSetWindowAttribute(Handle, 36, ref txt, 4); // title text color (Windows 11)
            Invalidate(true);
        }

        void Recolor(Control c)
        {
            foreach (Control ch in c.Controls)
            {
                if (ch is TextBox || ch is ComboBox) { ch.BackColor = Pal.Raised; ch.ForeColor = Pal.Text; }
                else if (ch is Panel && !(ch is Card) && ch != nav) ch.BackColor = Pal.Bg;
                Recolor(ch);
            }
        }

        // ---------- window / tray ----------

        void ShowWindow()
        {
            allowShow = true;
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        protected override void SetVisibleCore(bool value)
        {
            base.SetVisibleCore(allowShow && value);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                if (!tipShown) { tray.ShowBalloonTip(3000, AppName, "Still running in the tray. Click the icon to open it, right-click for quick actions.", ToolTipIcon.Info); tipShown = true; }
                return;
            }
            tray.Visible = false;
            base.OnFormClosing(e);
        }
    }

    // Tray menu in the theme colors. Actions ("Use TV now") are orange, status lines are gray.
    class TrayRenderer : ToolStripProfessionalRenderer
    {
        public TrayRenderer() : base(new TrayColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled ? Pal.Muted : e.Item.Tag as string == "primary" ? Pal.AccentText : Pal.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Ui.Icon(e.Graphics, "check", e.ImageRectangle, Pal.AccentText);
        }
    }

    class TrayColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Pal.Panel; } }
        public override Color ImageMarginGradientBegin { get { return Pal.Panel; } }
        public override Color ImageMarginGradientMiddle { get { return Pal.Panel; } }
        public override Color ImageMarginGradientEnd { get { return Pal.Panel; } }
        public override Color MenuBorder { get { return Pal.Line; } }
        public override Color MenuItemBorder { get { return Pal.Line; } }
        public override Color MenuItemSelected { get { return Pal.Raised; } }
        public override Color MenuItemSelectedGradientBegin { get { return Pal.Raised; } }
        public override Color MenuItemSelectedGradientEnd { get { return Pal.Raised; } }
        public override Color SeparatorDark { get { return Pal.Line; } }
        public override Color SeparatorLight { get { return Pal.Panel; } }
        public override Color CheckBackground { get { return Pal.Panel; } }
        public override Color CheckSelectedBackground { get { return Pal.Raised; } }
        public override Color CheckPressedBackground { get { return Pal.Raised; } }
    }
}
