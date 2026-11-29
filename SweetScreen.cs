// SweetScreen: per-monitor resolution/scale profiles, LG TV input control and sound switching.
// Build: build.cmd (uses the C# compiler that ships with Windows, no SDK needed).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Xml.Serialization;
using Microsoft.Win32;

namespace SweetScreen
{
    public class Profile
    {
        public string Key;
        public string Name;
        public int Width, Height, Hz;   // 0 = don't change
        public int Scale;               // percent, 0 = don't change
        public bool MakeMain;           // make main display when this monitor connects
    }

    public class Settings
    {
        public string Theme = "system"; // system | light | dark
        public List<Profile> Profiles = new List<Profile>();
        public string TvIp = "", TvKey = "", TvMonitorKey = "";
        public int TvInput = 4;      // HDMI port on the TV that the PC uses
        public bool TvAuto;          // TV screen on + main only while the TV shows that input
        public string AudioTv = "", AudioPc = ""; // default playback device when the TV is main / otherwise ("" = don't change)
        public bool AudioInit;
    }

    public class Monitor
    {
        public string Key, Name, Port, Gdi;
        public bool Primary;
        public int Width, Height, Hz, Scale;
        public Native.LUID Adapter, TargetAdapter;
        public uint SourceId, TargetId;
    }

    // Flat button that draws a clear disabled look (WinForms draws disabled text almost the same as dark-mode text).
    public class FlatButton : Button
    {
        public static Color DisabledFore = Color.Gray, DisabledBack = Color.Gainsboro;

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Enabled) return;
            var r = ClientRectangle;
            using (var b = new SolidBrush(DisabledBack)) e.Graphics.FillRectangle(b, r);
            using (var pen = new Pen(DisabledBack)) e.Graphics.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);
            TextRenderer.DrawText(e.Graphics, Text, Font, r, DisabledFore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    public class ModeItem
    {
        public int W, H, Hz;
        public override string ToString() { return W == 0 ? "Don't change" : W + " x " + H + " @ " + Hz + " Hz"; }
    }

    public class ScaleItem
    {
        public int Pct;
        public override string ToString() { return Pct == 0 ? "Don't change" : Pct + "%"; }
    }

    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct LUID { public uint Low; public int High; }
        [StructLayout(LayoutKind.Sequential)] public struct HEADER { public int type; public int size; public LUID adapterId; public uint id; }
        [StructLayout(LayoutKind.Sequential)] public struct PATH_SOURCE { public LUID adapterId; public uint id; public uint modeIdx; public uint status; }
        [StructLayout(LayoutKind.Sequential)]
        public struct PATH_TARGET
        {
            public LUID adapterId; public uint id; public uint modeIdx; public int tech; public int rotation; public int scaling;
            public uint refNum, refDen; public int scanline; public int available; public uint status;
        }
        [StructLayout(LayoutKind.Sequential)] public struct PATH_INFO { public PATH_SOURCE src; public PATH_TARGET tgt; public uint flags; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SOURCE_NAME { public HEADER h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string gdi; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct TARGET_NAME
        {
            public HEADER h; public uint flags; public int tech; public ushort mfg, product; public uint connector;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string friendly;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string path;
        }
        // Undocumented DPI scale get/set (types -3 / -4), same calls the Settings app uses.
        [StructLayout(LayoutKind.Sequential)] public struct DPI_GET { public HEADER h; public int min, cur, max; }
        [StructLayout(LayoutKind.Sequential)] public struct DPI_SET { public HEADER h; public int rel; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll")] public static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] public static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] PATH_INFO[] paths, ref uint numModes, [Out] byte[] modes, IntPtr topology);
        [DllImport("user32.dll")] public static extern int SetDisplayConfig(uint numPaths, [In] PATH_INFO[] paths, uint numModes, [In] byte[] modes, uint flags);
        [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo(ref SOURCE_NAME r);
        [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo(ref TARGET_NAME r);
        [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo(ref DPI_GET r);
        [DllImport("user32.dll")] public static extern int DisplayConfigSetDeviceInfo(ref DPI_SET r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ChangeDisplaySettingsEx(string dev, ref DEVMODE dm, IntPtr hwnd, uint flags, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ChangeDisplaySettingsEx(string dev, IntPtr dm, IntPtr hwnd, uint flags, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    }

    public static class Monitors
    {
        public static readonly int[] ScaleValues = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };
        const uint QDC_ONLY_ACTIVE_PATHS = 2, CDS_UPDATEREGISTRY = 1, CDS_SET_PRIMARY = 0x10, CDS_NORESET = 0x10000000;
        const int DM_POSITION = 0x20, DM_PELSWIDTH = 0x80000, DM_PELSHEIGHT = 0x100000, DM_DISPLAYFREQUENCY = 0x400000, DM_INTERLACED = 2;
        const uint SDC_TOPOLOGY_EXTEND = 0x4, SDC_USE_SUPPLIED_DISPLAY_CONFIG = 0x20, SDC_APPLY = 0x80, SDC_SAVE_TO_DATABASE = 0x200, SDC_ALLOW_CHANGES = 0x400;
        const int ERROR_INSUFFICIENT_BUFFER = 122, MODE_SIZE = 64, MODE_SOURCE = 1, MODE_POS_X = 28, MODE_POS_Y = 32;

        // "\\?\DISPLAY#GSM8184#5&...#{guid}" -> "GSM8184" (the monitor model code).
        // ponytail: two identical monitor models share a key; add the connector id to the key if that ever matters.
        public static string KeyFromPath(string path)
        {
            var parts = (path ?? "").Split('#');
            return parts.Length > 1 ? parts[1] : null;
        }

        // The DPI API works in steps relative to the monitor's recommended scale. min is <= 0 and -min is the recommended index.
        public static int ScaleFromRel(int min, int cur, int max)
        {
            int i = -min + Math.Max(min, Math.Min(max, cur));
            return i >= 0 && i < ScaleValues.Length ? ScaleValues[i] : 0;
        }

        public static int RelFromScale(int pct, int min, int max)
        {
            int i = Array.IndexOf(ScaleValues, pct);
            if (i < 0) return int.MinValue;
            int rel = i + min;
            return rel >= min && rel <= max ? rel : int.MinValue;
        }

        static Native.HEADER Header(int type, int size, Native.LUID adapter, uint id)
        {
            var h = new Native.HEADER(); h.type = type; h.size = size; h.adapterId = adapter; h.id = id; return h;
        }

        static string PortName(int tech)
        {
            switch (tech)
            {
                case 0: return "VGA";
                case 4: return "DVI";
                case 5: return "HDMI";
                case 10: case 11: return "DisplayPort";
                case 15: return "Wireless";
                default: return "Other";
            }
        }

        public static Native.DEVMODE Current(string gdi)
        {
            var dm = new Native.DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(Native.DEVMODE));
            Native.EnumDisplaySettings(gdi, -1, ref dm); // -1 = ENUM_CURRENT_SETTINGS
            return dm;
        }

        // Active paths + raw 64-byte mode records. Retries when the topology changes between the two calls (happens during connect).
        static bool Query(out Native.PATH_INFO[] paths, out byte[] modes)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                uint np, nm;
                if (Native.GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out np, out nm) != 0) break;
                paths = new Native.PATH_INFO[np];
                modes = new byte[nm * MODE_SIZE];
                int r = Native.QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero);
                if (r == ERROR_INSUFFICIENT_BUFFER) continue;
                if (r != 0) break;
                Array.Resize(ref paths, (int)np);
                Array.Resize(ref modes, (int)nm * MODE_SIZE);
                return true;
            }
            paths = null; modes = null;
            return false;
        }

        static int ModeInt(byte[] modes, uint idx, int offset) { return BitConverter.ToInt32(modes, (int)idx * MODE_SIZE + offset); }

        public static List<Monitor> List() { return TryList() ?? new List<Monitor>(); }

        // null = Windows could not be read right now (do not treat as "no monitors").
        public static List<Monitor> TryList()
        {
            Native.PATH_INFO[] paths;
            byte[] modes;
            if (!Query(out paths, out modes)) return null;
            var result = new List<Monitor>();

            for (int i = 0; i < paths.Length; i++)
            {
                var p = paths[i];
                var sn = new Native.SOURCE_NAME();
                sn.h = Header(1, Marshal.SizeOf(typeof(Native.SOURCE_NAME)), p.src.adapterId, p.src.id);
                var tn = new Native.TARGET_NAME();
                tn.h = Header(2, Marshal.SizeOf(typeof(Native.TARGET_NAME)), p.tgt.adapterId, p.tgt.id);
                if (Native.DisplayConfigGetDeviceInfo(ref sn) != 0 || Native.DisplayConfigGetDeviceInfo(ref tn) != 0) return null;

                var m = new Monitor();
                m.Gdi = sn.gdi;
                m.Name = string.IsNullOrEmpty(tn.friendly) ? sn.gdi : tn.friendly;
                m.Key = KeyFromPath(tn.path) ?? m.Name;
                m.Port = PortName(tn.tech);
                m.Adapter = p.src.adapterId;
                m.SourceId = p.src.id;
                m.TargetAdapter = p.tgt.adapterId;
                m.TargetId = p.tgt.id;
                var dm = Current(m.Gdi);
                m.Width = dm.dmPelsWidth; m.Height = dm.dmPelsHeight; m.Hz = dm.dmDisplayFrequency;
                // The main display is the source whose mode sits at 0,0.
                m.Primary = ModeInt(modes, p.src.modeIdx, MODE_POS_X) == 0 && ModeInt(modes, p.src.modeIdx, MODE_POS_Y) == 0;

                var g = new Native.DPI_GET();
                g.h = Header(-3, Marshal.SizeOf(typeof(Native.DPI_GET)), m.Adapter, m.SourceId);
                if (Native.DisplayConfigGetDeviceInfo(ref g) == 0) m.Scale = ScaleFromRel(g.min, g.cur, g.max);
                result.Add(m);
            }
            return result;
        }

        public static List<ModeItem> Modes(string gdi)
        {
            var list = new List<ModeItem>();
            var dm = new Native.DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(Native.DEVMODE));
            for (int i = 0; Native.EnumDisplaySettings(gdi, i, ref dm); i++)
            {
                if (dm.dmBitsPerPel != 32 || (dm.dmDisplayFlags & DM_INTERLACED) != 0) continue;
                if (!list.Any(x => x.W == dm.dmPelsWidth && x.H == dm.dmPelsHeight && x.Hz == dm.dmDisplayFrequency))
                    list.Add(new ModeItem { W = dm.dmPelsWidth, H = dm.dmPelsHeight, Hz = dm.dmDisplayFrequency });
            }
            return list.OrderByDescending(x => x.W).ThenByDescending(x => x.H).ThenByDescending(x => x.Hz).ToList();
        }

        public static int SetMode(string gdi, int w, int h, int hz)
        {
            var dm = Current(gdi);
            dm.dmPelsWidth = w; dm.dmPelsHeight = h;
            dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT;
            if (hz > 0) { dm.dmDisplayFrequency = hz; dm.dmFields |= DM_DISPLAYFREQUENCY; }
            return Native.ChangeDisplaySettingsEx(gdi, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
        }

        public static bool SetScale(Monitor m, int pct)
        {
            var g = new Native.DPI_GET();
            g.h = Header(-3, Marshal.SizeOf(typeof(Native.DPI_GET)), m.Adapter, m.SourceId);
            if (Native.DisplayConfigGetDeviceInfo(ref g) != 0) return false;
            int rel = RelFromScale(pct, g.min, g.max);
            if (rel == int.MinValue) return false;
            var s = new Native.DPI_SET();
            s.h = Header(-4, Marshal.SizeOf(typeof(Native.DPI_SET)), m.Adapter, m.SourceId);
            s.rel = rel;
            return Native.DisplayConfigSetDeviceInfo(ref s) == 0;
        }

        // Main display = the source at 0,0. Shift every source by the same offset so this one lands there, in one atomic call.
        public static int SetPrimary(Monitor m)
        {
            Native.PATH_INFO[] paths;
            byte[] modes;
            if (Query(out paths, out modes))
            {
                var p = paths.FirstOrDefault(x => x.src.adapterId.Low == m.Adapter.Low && x.src.adapterId.High == m.Adapter.High && x.src.id == m.SourceId);
                if (p.src.modeIdx != 0xFFFFFFFF && p.src.modeIdx * MODE_SIZE < modes.Length)
                {
                    int dx = ModeInt(modes, p.src.modeIdx, MODE_POS_X), dy = ModeInt(modes, p.src.modeIdx, MODE_POS_Y);
                    for (uint k = 0; k * MODE_SIZE < modes.Length; k++)
                    {
                        if (ModeInt(modes, k, 0) != MODE_SOURCE) continue;
                        WriteInt(modes, k, MODE_POS_X, ModeInt(modes, k, MODE_POS_X) - dx);
                        WriteInt(modes, k, MODE_POS_Y, ModeInt(modes, k, MODE_POS_Y) - dy);
                    }
                    int r = Native.SetDisplayConfig((uint)paths.Length, paths, (uint)(modes.Length / MODE_SIZE), modes,
                        SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_SAVE_TO_DATABASE);
                    if (r == 0) return 0;
                }
            }
            return SetPrimaryLegacy(m.Gdi);
        }

        static void WriteInt(byte[] modes, uint idx, int offset, int value)
        {
            Array.Copy(BitConverter.GetBytes(value), 0, modes, (int)idx * MODE_SIZE + offset, 4);
        }

        // Turn one screen off (like unplugging it): apply the active config without its path.
        public static int Disable(Monitor m)
        {
            Native.PATH_INFO[] paths;
            byte[] modes;
            if (!Query(out paths, out modes)) return -1;
            var keep = paths.Where(x => !(x.tgt.adapterId.Low == m.TargetAdapter.Low && x.tgt.adapterId.High == m.TargetAdapter.High && x.tgt.id == m.TargetId)).ToArray();
            if (keep.Length == 0 || keep.Length == paths.Length) return -1; // never turn off the last screen
            // Keep only the mode records the remaining paths use, and renumber them.
            var used = new List<byte[]>();
            var map = new Dictionary<uint, uint>();
            Func<uint, uint> remap = idx =>
            {
                if (idx == 0xFFFFFFFF) return idx;
                uint n;
                if (!map.TryGetValue(idx, out n))
                {
                    n = (uint)used.Count;
                    map[idx] = n;
                    var rec = new byte[MODE_SIZE];
                    Array.Copy(modes, (int)idx * MODE_SIZE, rec, 0, MODE_SIZE);
                    used.Add(rec);
                }
                return n;
            };
            for (int i = 0; i < keep.Length; i++)
            {
                keep[i].src.modeIdx = remap(keep[i].src.modeIdx);
                keep[i].tgt.modeIdx = remap(keep[i].tgt.modeIdx);
            }
            var newModes = used.SelectMany(x => x).ToArray();
            return Native.SetDisplayConfig((uint)keep.Length, keep, (uint)used.Count, newModes,
                SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES | SDC_SAVE_TO_DATABASE);
        }

        // Turn every connected screen on, in "Extend" mode (same as Win+P > Extend).
        public static int EnableExtend()
        {
            return Native.SetDisplayConfig(0, null, 0, null, SDC_APPLY | SDC_TOPOLOGY_EXTEND);
        }

        // Fallback: older GDI path. A 24H2 report says it can fail there, so it only runs if SetDisplayConfig fails.
        static int SetPrimaryLegacy(string gdi)
        {
            var target = Current(gdi);
            int dx = target.dmPositionX, dy = target.dmPositionY;
            foreach (var name in List().Select(x => x.Gdi).Distinct())
            {
                var dm = Current(name);
                dm.dmPositionX -= dx; dm.dmPositionY -= dy;
                dm.dmFields = DM_POSITION;
                uint flags = CDS_UPDATEREGISTRY | CDS_NORESET | (name == gdi ? CDS_SET_PRIMARY : 0);
                int r = Native.ChangeDisplaySettingsEx(name, ref dm, IntPtr.Zero, flags, IntPtr.Zero);
                if (r != 0) return r;
            }
            return Native.ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
        }
    }

    public class MainForm : Form
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", AppName = "SweetScreen";
        static readonly string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName, "settings.xml");
        Settings settings;
        List<Monitor> mons = new List<Monitor>();
        HashSet<string> known = new HashSet<string>();
        ListView list;
        ComboBox cboMode, cboScale;
        CheckBox chkMain, chkStartup;
        Button btnTheme, btnSave, btnDelete, btnApply, btnMain;
        Label lblMain, lblStatus;
        NotifyIcon tray;
        Timer debounce, tvDebounce;
        bool allowShow, exiting, tipShown;
        LgTv tv;
        TextBox txtTvIp;
        ComboBox cboTvInput;
        CheckBox chkTvAuto;
        Label lblTv;
        bool pendingTvMain, tvWasConnected;
        ComboBox cboAudioTv, cboAudioPc;
        Timer audioRetry;
        string audioMainKey, audioTarget;
        int audioTries;
        DateTime tvLostAt = DateTime.Now;
        Color cBg, cField, cFg, cBorder;

        public MainForm(bool startHidden)
        {
            allowShow = !startHidden;
            settings = LoadSettings();
            BuildUi();
            CreateHandle();

            tray = new NotifyIcon { Icon = AppIcon(SystemInformation.SmallIconSize), Text = "SweetScreen", Visible = true, ContextMenuStrip = new ContextMenuStrip() };
            tray.DoubleClick += delegate { ShowWindow(); };

            debounce = new Timer { Interval = 1500 };
            debounce.Tick += delegate { debounce.Stop(); OnDisplaysChanged(); };
            SystemEvents.DisplaySettingsChanged += delegate { BeginInvoke((MethodInvoker)delegate { debounce.Stop(); debounce.Start(); }); };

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
            RefreshUi();
            ApplyTheme();
            StartTv();
        }

        void BuildUi()
        {
            Text = "SweetScreen";
            Icon = AppIcon(Size.Empty);
            AutoScaleMode = AutoScaleMode.None; // sized by hand below; WinForms auto-scale did not scale on the 200% TV
            Font = new Font("Segoe UI", 9.5F);
            float dpi;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f;
            ClientSize = new Size((int)(880 * dpi), (int)(460 * dpi));
            FormBorderStyle = FormBorderStyle.FixedSingle; // fixed size, no resize
            MaximizeBox = false;

            list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, OwnerDraw = true, BorderStyle = BorderStyle.FixedSingle };
            foreach (var c in new[] { "Monitor", "Port", "Resolution", "Scale", "Main", "Profile" }) list.Columns.Add(c);
            list.DrawColumnHeader += DrawHeader;
            list.DrawItem += (s, e) => e.DrawDefault = true;
            list.DrawSubItem += (s, e) => e.DrawDefault = true;
            list.SelectedIndexChanged += delegate { LoadEditor(); };

            lblMain = new Label { AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 8, 12, 3) };
            btnTheme = new FlatButton { AutoSize = true };
            btnTheme.Click += delegate { settings.Theme = settings.Theme == "system" ? "light" : settings.Theme == "light" ? "dark" : "system"; SaveSettings(); ApplyTheme(); };
            var btnRefresh = new FlatButton { Text = "Refresh", AutoSize = true };
            btnRefresh.Click += delegate { RefreshUi(); };
            chkStartup = new CheckBox { Text = "Start with Windows", AutoSize = true, Margin = new Padding(12, 7, 3, 3) };
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) chkStartup.Checked = k != null && k.GetValue(AppName) != null;
            chkStartup.CheckedChanged += delegate { SetStartup(chkStartup.Checked); };
            var top = Row(lblMain, btnRefresh, btnTheme, chkStartup);
            top.Dock = DockStyle.Top;
            top.Padding = new Padding(6);

            cboMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
            cboScale = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
            cboScale.Items.Add(new ScaleItem());
            foreach (var v in Monitors.ScaleValues) cboScale.Items.Add(new ScaleItem { Pct = v });
            chkMain = new CheckBox { Text = "Make main display when it connects", AutoSize = true, Margin = new Padding(12, 6, 3, 3) };

            btnSave = new FlatButton { Text = "Save profile", AutoSize = true };
            btnSave.Click += delegate { SaveProfile(); };
            btnDelete = new FlatButton { Text = "Delete profile", AutoSize = true };
            btnDelete.Click += delegate { DeleteProfile(); };
            btnApply = new FlatButton { Text = "Apply now", AutoSize = true };
            btnApply.Click += delegate { var m = Selected(); if (m != null) { Status(Apply(EditorProfile(m), m, false)); RefreshUi(); } };
            btnMain = new FlatButton { Text = "Make main now", AutoSize = true };
            btnMain.Click += delegate { var m = Selected(); if (m != null) MakeMain(m); };

            lblStatus = new Label { AutoSize = true, Margin = new Padding(3, 6, 3, 3) };
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(6) };
            bottom.Controls.Add(Row(Lbl("Resolution"), cboMode, Lbl("Scale (zoom)"), cboScale, chkMain));
            bottom.Controls.Add(Row(btnSave, btnDelete, btnApply, btnMain));
            txtTvIp = new TextBox { Width = TextRenderer.MeasureText("255.255.255.255", Font).Width + 12, Text = settings.TvIp, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(3, 5, 3, 3) };
            cboTvInput = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            for (int i = 1; i <= 4; i++) cboTvInput.Items.Add("HDMI " + i);
            cboTvInput.SelectedIndex = Math.Max(0, Math.Min(3, settings.TvInput - 1));
            cboTvInput.Font = Font;
            FitCombo(cboTvInput);
            cboTvInput.SelectedIndexChanged += delegate { settings.TvInput = cboTvInput.SelectedIndex + 1; SaveSettings(); OnTvChanged(); };
            var btnTvConnect = new FlatButton { Text = "Connect", AutoSize = true };
            btnTvConnect.Click += delegate
            {
                string ip = txtTvIp.Text.Trim();
                if (ip != settings.TvIp) settings.TvKey = ""; // a different TV needs its own pairing
                settings.TvIp = ip;
                SaveSettings();
                StartTv();
            };
            chkTvAuto = new CheckBox { Text = "Use the TV screen only when it shows the PC", AutoSize = true, Checked = settings.TvAuto, Margin = new Padding(12, 6, 3, 3) };
            chkTvAuto.CheckedChanged += delegate { settings.TvAuto = chkTvAuto.Checked; SaveSettings(); OnTvChanged(); };
            lblTv = new Label { AutoSize = true, Margin = new Padding(3, 6, 3, 3) };
            bottom.Controls.Add(Row(Lbl("LG TV IP"), txtTvIp, Lbl("PC input"), cboTvInput, btnTvConnect, chkTvAuto));
            cboAudioTv = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            cboAudioPc = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            FillAudio();
            cboAudioTv.SelectedIndexChanged += delegate { settings.AudioTv = ((AudioDevice)cboAudioTv.SelectedItem).Id; SaveSettings(); };
            cboAudioPc.SelectedIndexChanged += delegate { settings.AudioPc = ((AudioDevice)cboAudioPc.SelectedItem).Id; SaveSettings(); };
            bottom.Controls.Add(lblTv);
            bottom.Controls.Add(Row(Lbl("Sound when TV is main"), cboAudioTv, Lbl("otherwise"), cboAudioPc));
            bottom.Controls.Add(lblStatus);

            Controls.Add(list);
            Controls.Add(top);
            Controls.Add(bottom);
        }

        static FlowLayoutPanel Row(params Control[] items)
        {
            var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            p.Controls.AddRange(items);
            return p;
        }

        static Label Lbl(string text) { return new Label { Text = text, AutoSize = true, Margin = new Padding(3, 7, 3, 3) }; }

        void DrawHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            using (var b = new SolidBrush(cBg)) e.Graphics.FillRectangle(b, e.Bounds);
            using (var pen = new Pen(cBorder)) e.Graphics.DrawLine(pen, e.Bounds.Right - 1, e.Bounds.Top, e.Bounds.Right - 1, e.Bounds.Bottom);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, list.Font, Rectangle.Inflate(e.Bounds, -4, 0), cFg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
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
                var tvMon = now.FirstOrDefault(m => m.Key == settings.TvMonitorKey);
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
                FitCombo(c);
            }
        }

        // When the main display changes, switch the default sound device. Only on a change, so manual picks stay.
        void SyncAudio()
        {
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
            if (Audio.DefaultId() == audioTarget || Audio.SetDefault(audioTarget)) { FillAudio(); return; }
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
            if (settings.TvIp == "") { lblTv.Text = "TV: type the TV IP and click Connect."; return; }
            var t = new LgTv(settings.TvIp, settings.TvKey);
            t.Changed = () => { if (IsHandleCreated) BeginInvoke((MethodInvoker)delegate { if (t == tv) OnTvChanged(); }); };
            t.KeySaved = key => { if (IsHandleCreated) BeginInvoke((MethodInvoker)delegate { settings.TvKey = key; SaveSettings(); }); };
            tv = t;
            lblTv.Text = "TV: connecting to " + settings.TvIp + "...";
            t.Start();
        }

        string TvInputApp() { return "com.webos.app.hdmi" + settings.TvInput; }

        bool TvPoweredOn() { return tv.Power == "" || tv.Power == "Active"; }

        void OnTvChanged()
        {
            if (tv == null) return;
            if (tvWasConnected && !tv.Connected) tvLostAt = DateTime.Now;
            tvWasConnected = tv.Connected;
            if (tv.Connected)
                lblTv.Text = !TvPoweredOn() ? "TV: off (" + tv.Power + ")"
                    : tv.AppId == TvInputApp() ? "TV: showing HDMI " + settings.TvInput + " (the PC)"
                    : "TV: showing " + (tv.AppId == "" ? "the home screen" : tv.AppId);
            else
                lblTv.Text = tv.WaitingForPairing ? "TV: accept the connection prompt on the TV with the remote."
                    : "TV: not connected" + (tv.LastError != "" ? " (" + tv.LastError + ")" : "");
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

            var mons = Monitors.TryList();
            if (mons == null) { tvDebounce.Start(); return; }
            var tvMon = mons.FirstOrDefault(m => m.Key == settings.TvMonitorKey);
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
                var other = mons.FirstOrDefault(m => m.Key != settings.TvMonitorKey);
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

        void MakeMain(Monitor m)
        {
            int r = Monitors.SetPrimary(m);
            Status(r == 0 ? m.Name + " is now the main display." : "Could not change main display (code " + r + ").");
            RefreshUi();
        }

        Profile Find(string key) { return settings.Profiles.FirstOrDefault(p => p.Key == key); }

        Monitor Selected() { return list.SelectedItems.Count > 0 ? (Monitor)list.SelectedItems[0].Tag : null; }

        Profile EditorProfile(Monitor m)
        {
            var mode = (ModeItem)cboMode.SelectedItem ?? new ModeItem();
            var scale = (ScaleItem)cboScale.SelectedItem ?? new ScaleItem();
            return new Profile { Key = m.Key, Name = m.Name, Width = mode.W, Height = mode.H, Hz = mode.Hz, Scale = scale.Pct, MakeMain = chkMain.Checked };
        }

        void SaveProfile()
        {
            var m = Selected();
            if (m == null) return;
            settings.Profiles.RemoveAll(p => p.Key == m.Key);
            settings.Profiles.Add(EditorProfile(m));
            SaveSettings();
            Status("Saved profile for " + m.Name + ". It applies each time this monitor connects. Click \"Apply now\" to use it now.");
            RefreshUi();
        }

        void DeleteProfile()
        {
            var m = Selected();
            if (m == null) return;
            settings.Profiles.RemoveAll(p => p.Key == m.Key);
            SaveSettings();
            Status("Deleted profile for " + m.Name + ".");
            RefreshUi();
        }

        void RefreshUi()
        {
            var sel = Selected();
            string selKey = sel != null ? sel.Key : null;
            mons = Monitors.List();
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var m in mons)
            {
                var it = new ListViewItem(new[] {
                    m.Name, m.Port, m.Width + " x " + m.Height + " @ " + m.Hz + " Hz",
                    m.Scale > 0 ? m.Scale + "%" : "?", m.Primary ? "Yes" : "", Find(m.Key) != null ? "Saved" : "" });
                it.Tag = m;
                list.Items.Add(it);
                if (m.Key == selKey) it.Selected = true;
            }
            if (list.SelectedItems.Count == 0 && list.Items.Count > 0) list.Items[0].Selected = true;
            // Each column fits its header and its longest value. The last column fills the rest (no unpainted header gap).
            int used = 0;
            for (int i = 0; i < list.Columns.Count; i++)
            {
                var col = list.Columns[i];
                int w = TextRenderer.MeasureText(col.Text, list.Font).Width;
                foreach (ListViewItem it in list.Items) w = Math.Max(w, TextRenderer.MeasureText(it.SubItems[i].Text, list.Font).Width);
                col.Width = w + 20;
                if (i < list.Columns.Count - 1) used += col.Width;
                else col.Width = Math.Max(col.Width, list.ClientSize.Width - used);
            }
            list.EndUpdate();

            var main = mons.FirstOrDefault(m => m.Primary);
            lblMain.Text = "Main display: " + (main != null ? main.Name + " (" + main.Port + ")" : "none");
            LoadEditor();
            BuildTrayMenu();
        }

        void LoadEditor()
        {
            var m = Selected();
            foreach (Control c in new Control[] { cboMode, cboScale, chkMain, btnSave, btnDelete, btnApply, btnMain }) c.Enabled = m != null;
            if (m == null) return;
            var p = Find(m.Key);
            cboMode.Items.Clear();
            cboMode.Items.Add(new ModeItem());
            cboMode.SelectedIndex = 0;
            foreach (var mode in Monitors.Modes(m.Gdi))
            {
                int i = cboMode.Items.Add(mode);
                if (p != null && p.Width == mode.W && p.Height == mode.H && p.Hz == mode.Hz) cboMode.SelectedIndex = i;
            }
            cboScale.SelectedIndex = 0;
            for (int i = 0; i < cboScale.Items.Count; i++)
                if (p != null && ((ScaleItem)cboScale.Items[i]).Pct == p.Scale) cboScale.SelectedIndex = i;
            chkMain.Checked = p != null && p.MakeMain;
            btnDelete.Enabled = p != null;
            btnMain.Enabled = !m.Primary;
            FitCombo(cboMode);
            FitCombo(cboScale);
        }

        void BuildTrayMenu()
        {
            var menu = tray.ContextMenuStrip;
            menu.Items.Clear();
            menu.Items.Add("Open", null, delegate { ShowWindow(); });
            menu.Items.Add(new ToolStripSeparator());
            foreach (var m in mons)
            {
                var mm = m;
                var item = new ToolStripMenuItem("Make main: " + m.Name + " (" + m.Port + ")") { Checked = m.Primary };
                item.Click += delegate { MakeMain(mm); };
                menu.Items.Add(item);
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { exiting = true; if (tv != null) tv.Stop(); Application.Exit(); });
        }

        void Status(string text) { lblStatus.Text = text; }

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

        void ApplyTheme()
        {
            bool dark = settings.Theme == "dark" || (settings.Theme == "system" && SystemIsDark());
            cBg = dark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(243, 243, 243);
            cField = dark ? Color.FromArgb(45, 45, 45) : Color.White;
            cFg = dark ? Color.FromArgb(240, 240, 240) : Color.FromArgb(20, 20, 20);
            cBorder = dark ? Color.FromArgb(80, 80, 80) : Color.FromArgb(200, 200, 200);
            FlatButton.DisabledFore = dark ? Color.FromArgb(105, 105, 105) : Color.FromArgb(165, 165, 165);
            FlatButton.DisabledBack = dark ? Color.FromArgb(38, 38, 38) : Color.FromArgb(235, 235, 235);
            btnTheme.Text = "Theme: " + char.ToUpper(settings.Theme[0]) + settings.Theme.Substring(1);
            Recolor(this);
            int v = dark ? 1 : 0;
            Native.DwmSetWindowAttribute(Handle, 20, ref v, 4); // dark title bar
            list.Invalidate();
        }

        // Width = longest item, so no option is cut.
        static void FitCombo(ComboBox c)
        {
            int w = 0;
            foreach (var item in c.Items) w = Math.Max(w, TextRenderer.MeasureText(item.ToString(), c.Font).Width);
            c.Width = w + SystemInformation.VerticalScrollBarWidth + 12;
            c.DropDownWidth = c.Width;
        }

        void Recolor(Control c)
        {
            c.ForeColor = cFg;
            c.BackColor = c is ListView || c is ComboBox || c is Button || c is TextBox ? cField : cBg;
            var b = c as Button;
            if (b != null) { b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = cBorder; }
            var cb = c as ComboBox;
            if (cb != null) cb.FlatStyle = FlatStyle.Flat;
            foreach (Control child in c.Controls) Recolor(child);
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
                if (!tipShown) { tray.ShowBalloonTip(3000, "SweetScreen", "Still running in the tray. Right-click the icon for options or Exit.", ToolTipIcon.Info); tipShown = true; }
                return;
            }
            tray.Visible = false;
            base.OnFormClosing(e);
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Contains("--selftest")) return SelfTest();
            if (args.Length == 4 && args[0] == "--tvprobe") return TvProbe(args[1], int.Parse(args[2]), args[3]);
            if (args.Length == 2 && args[0] == "--dump")
            {
                File.WriteAllLines(args[1], Monitors.List().Select(m =>
                    m.Key + " | " + m.Name + " | " + m.Port + " | " + m.Gdi + " | " + m.Width + "x" + m.Height + "@" + m.Hz + " | scale " + m.Scale + " | main " + m.Primary +
                    " | modes " + Monitors.Modes(m.Gdi).Count)
                    .Concat(Audio.List().Select(d => "audio | " + d.Name + " | " + d.Id + (d.Id == Audio.DefaultId() ? " | default" : ""))));
                return 0;
            }

            bool fresh;
            using (var mutex = new System.Threading.Mutex(true, "SweetScreen.SingleInstance", out fresh))
            {
                if (!fresh) { MessageBox.Show("SweetScreen is already running. Look for its icon in the tray.", "SweetScreen"); return 0; }
                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(args.Contains("--tray")));
            }
            return 0;
        }

        // Connects to the TV for N seconds and logs every state change. Saves the pairing key for the app.
        static int TvProbe(string ip, int seconds, string outFile)
        {
            var s = MainForm.LoadSettings();
            var tv = new LgTv(ip, s.TvIp == ip ? s.TvKey : "");
            var log = new List<string>();
            Action write = () => { lock (log) { log.Add(DateTime.Now.ToString("HH:mm:ss") + " connected=" + tv.Connected + " pairing=" + tv.WaitingForPairing +
                " app=" + tv.AppId + " power=" + tv.Power + " error=" + tv.LastError); File.WriteAllLines(outFile, log); } };
            tv.Changed = write;
            tv.KeySaved = key => { s.TvIp = ip; s.TvKey = key; MainForm.SaveTo(s); };
            tv.Start();
            System.Threading.Thread.Sleep(seconds * 1000);
            tv.Stop();
            write();
            return tv.ClientKey != "" && tv.ClientKey != null ? 0 : 1;
        }

        // Exit code 0 = pass. Checks struct layouts (wrong sizes break every Windows call) and the scale math.
        static int SelfTest()
        {
            var fails = new List<string>();
            Action<bool, string> check = (ok, name) => { if (!ok) fails.Add(name); };
            check(Marshal.SizeOf(typeof(Native.DEVMODE)) == 220, "DEVMODE size");
            check(Marshal.SizeOf(typeof(Native.PATH_INFO)) == 72, "PATH_INFO size");
            check(Marshal.SizeOf(typeof(Native.SOURCE_NAME)) == 84, "SOURCE_NAME size");
            check(Marshal.SizeOf(typeof(Native.TARGET_NAME)) == 420, "TARGET_NAME size");
            check(Monitors.KeyFromPath(@"\\?\DISPLAY#GSM8184#5&55f5d6&0&UID24832#{e6f07b5f}") == "GSM8184", "KeyFromPath");
            check(Monitors.KeyFromPath("") == null, "KeyFromPath empty");
            // recommended 150% (min = -2), current one step up = 175%
            check(Monitors.ScaleFromRel(-2, 1, 3) == 175, "ScaleFromRel");
            check(Monitors.ScaleFromRel(-2, 5, 3) == 225, "ScaleFromRel clamps to max");
            check(Monitors.ScaleFromRel(-2, -4, 3) == 100, "ScaleFromRel clamps to min");
            check(Marshal.SizeOf(typeof(Native.DPI_SET)) == 24, "DPI_SET size");
            check(Monitors.RelFromScale(150, -2, 3) == 0, "RelFromScale recommended");
            check(Monitors.RelFromScale(100, -2, 3) == -2, "RelFromScale min");
            check(Monitors.RelFromScale(225, -2, 3) == 3, "RelFromScale max");
            check(Monitors.RelFromScale(250, -2, 3) == int.MinValue, "RelFromScale above max");
            check(Monitors.RelFromScale(110, -2, 3) == int.MinValue, "RelFromScale unknown value");
            if (fails.Count > 0) File.WriteAllLines("selftest-failures.txt", fails);
            return fails.Count;
        }
    }
}
