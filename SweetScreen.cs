// SweetScreen: per-monitor resolution/scale profiles, LG TV input control and sound switching.
// This file: settings, Windows display APIs, entry point. The window is in MainForm.cs, its controls in Ui.cs.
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
        public bool AudioFollow = true; // switch the sound device when the main screen changes
        public string TvName = "";      // the TV's screen name, shown while its screen is off
    }

    public class Monitor
    {
        public string Key, Name, Port, Gdi;
        public bool Primary;
        public int Width, Height, Hz, Scale;
        public Native.LUID Adapter, TargetAdapter;
        public uint SourceId, TargetId;
    }

    public class ModeItem
    {
        public int W, H, Hz;
        public override string ToString() { return W == 0 ? "Don't change" : W + " x " + H + " @ " + Hz + " Hz"; }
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
                var form = new MainForm(args.Contains("--tray"));
                var page = args.FirstOrDefault(a => a.StartsWith("--page=")); // opens on a page, for screenshots
                if (page != null) form.ShowPage(int.Parse(page.Substring(7)));
                Application.Run(form);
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
