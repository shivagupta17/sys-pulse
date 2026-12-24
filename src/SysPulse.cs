// SysPulse — Minimalist Windows 11 System Metrics Overlay
// Monitors CPU, GPU (NVML + PDH fallback), RAM, and Network Upload/Download speed.
// Zero third-party dependencies, zero explorer.exe injection. Built with .NET Framework csc.exe.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

using WinForms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaFontFamily = System.Windows.Media.FontFamily;
using MediaOrientation = System.Windows.Controls.Orientation;
using MediaHorizontalAlignment = System.Windows.HorizontalAlignment;
using MediaVerticalAlignment = System.Windows.VerticalAlignment;
using WpfPath = System.Windows.Shapes.Path;
using WpfRect = System.Windows.Shapes.Rectangle;
using WpfPoint = System.Windows.Point;
using WpfApplication = System.Windows.Application;

namespace SysPulse
{
    public enum DisplayMode { Taskbar, Floating }
    public enum LayoutMode { SingleLine, TwoRow }
    public enum ThemeMode { Auto, Light, Dark }
    public enum NetUnitMode { Bytes, Bits }

    public sealed class AppSettings
    {
        public DisplayMode Mode = DisplayMode.Taskbar;
        public LayoutMode Layout = LayoutMode.SingleLine;
        public ThemeMode Theme = ThemeMode.Auto;
        public NetUnitMode NetUnit = NetUnitMode.Bytes;
        public int RefreshMs = 1000;
        public bool HideInFullscreen = true;
        public bool ClickThrough = false;
        public bool ShowUsageBars = true;
        public int TaskbarOffsetX = 10;
        public double FloatX = double.NaN;
        public double FloatY = double.NaN;

        public static string SettingsDir
        {
            get
            {
                return System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "SysPulse");
            }
        }

        public static string SettingsPath
        {
            get { return System.IO.Path.Combine(SettingsDir, "settings.ini"); }
        }

        public static AppSettings Load()
        {
            var s = new AppSettings();
            try
            {
                if (!File.Exists(SettingsPath)) return s;
                foreach (string rawLine in File.ReadAllLines(SettingsPath))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();

                    switch (key)
                    {
                        case "Mode":
                            Enum.TryParse(val, true, out s.Mode);
                            break;
                        case "Layout":
                            Enum.TryParse(val, true, out s.Layout);
                            break;
                        case "Theme":
                            Enum.TryParse(val, true, out s.Theme);
                            break;
                        case "NetUnit":
                            Enum.TryParse(val, true, out s.NetUnit);
                            break;
                        case "RefreshMs":
                            int r;
                            if (int.TryParse(val, out r) && (r == 500 || r == 1000 || r == 2000))
                                s.RefreshMs = r;
                            break;
                        case "HideInFullscreen":
                            bool hf;
                            if (bool.TryParse(val, out hf)) s.HideInFullscreen = hf;
                            break;
                        case "ClickThrough":
                            bool ct;
                            if (bool.TryParse(val, out ct)) s.ClickThrough = ct;
                            break;
                        case "ShowUsageBars":
                            bool sb;
                            if (bool.TryParse(val, out sb)) s.ShowUsageBars = sb;
                            break;
                        case "TaskbarOffsetX":
                            int ox;
                            if (int.TryParse(val, out ox)) s.TaskbarOffsetX = Math.Max(0, Math.Min(4000, ox));
                            break;
                        case "FloatX":
                            double fx;
                            if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out fx))
                                s.FloatX = fx;
                            break;
                        case "FloatY":
                            double fy;
                            if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out fy))
                                s.FloatY = fy;
                            break;
                    }
                }
            }
            catch { /* Ignore corrupted settings; fall back to defaults */ }
            return s;
        }

        public void Save()
        {
            try
            {
                if (!Directory.Exists(SettingsDir))
                    Directory.CreateDirectory(SettingsDir);

                var sb = new StringBuilder();
                sb.AppendLine("# SysPulse Settings");
                sb.AppendLine("Mode=" + Mode);
                sb.AppendLine("Layout=" + Layout);
                sb.AppendLine("Theme=" + Theme);
                sb.AppendLine("NetUnit=" + NetUnit);
                sb.AppendLine("RefreshMs=" + RefreshMs);
                sb.AppendLine("HideInFullscreen=" + HideInFullscreen);
                sb.AppendLine("ClickThrough=" + ClickThrough);
                sb.AppendLine("ShowUsageBars=" + ShowUsageBars);
                sb.AppendLine("TaskbarOffsetX=" + TaskbarOffsetX);
                if (!double.IsNaN(FloatX))
                    sb.AppendLine("FloatX=" + FloatX.ToString("F0", CultureInfo.InvariantCulture));
                if (!double.IsNaN(FloatY))
                    sb.AppendLine("FloatY=" + FloatY.ToString("F0", CultureInfo.InvariantCulture));

                File.WriteAllText(SettingsPath, sb.ToString(), Encoding.UTF8);
            }
            catch { /* Ignore write errors */ }
        }
    }

    public sealed class MetricsSnapshot
    {
        public double CpuPercent;
        public double RamPercent;
        public double RamUsedGb;
        public double RamTotalGb;
        public double GpuPercent;
        public bool GpuAvailable;
        public string GpuName = "";
        public double GpuVramUsedGb;
        public double GpuVramTotalGb;
        public int GpuTempC = -1;
        public double NetUpBytesPerSec;
        public double NetDownBytesPerSec;
        public string ActiveNicName = "";
    }

    public sealed class SystemMonitor : IDisposable
    {
        // --- Win32 CPU & RAM ---
        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint Low;
            public uint High;
            public ulong Value { get { return ((ulong)High << 32) | Low; } }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        // --- NVML (NVIDIA Management Library) ---
        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlUtilization { public uint gpu; public uint memory; }

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlMemory { public ulong total; public ulong free; public ulong used; }

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlInit_v2();

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlShutdown();

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetCount_v2(out uint deviceCount);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization utilization);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out NvmlMemory memory);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint temp);

        // --- State ---
        private bool _hasPrevCpu;
        private ulong _prevIdle;
        private ulong _prevKernel;
        private ulong _prevUser;

        private bool _nvmlReady;
        private IntPtr _nvmlDevice = IntPtr.Zero;
        private string _gpuName = "";

        private bool _hasPrevNet;
        private long _prevRx;
        private long _prevTx;
        private readonly Stopwatch _netWatch = new Stopwatch();
        private readonly Dictionary<string, long[]> _nicPrev = new Dictionary<string, long[]>();
        private int _nicCacheTick;
        private string _cachedNicName = "";

        public SystemMonitor()
        {
            InitNvml();
            // Prime CPU & Network baselines
            Sample();
        }

        private void InitNvml()
        {
            try
            {
                if (nvmlInit_v2() == 0)
                {
                    uint count;
                    if (nvmlDeviceGetCount_v2(out count) == 0 && count > 0)
                    {
                        IntPtr dev;
                        if (nvmlDeviceGetHandleByIndex_v2(0, out dev) == 0)
                        {
                            _nvmlDevice = dev;
                            _nvmlReady = true;
                            var sb = new StringBuilder(128);
                            if (nvmlDeviceGetName(dev, sb, (uint)sb.Capacity) == 0)
                                _gpuName = sb.ToString();
                        }
                    }
                    else
                    {
                        nvmlShutdown();
                    }
                }
            }
            catch
            {
                _nvmlReady = false;
            }
        }

        public MetricsSnapshot Sample()
        {
            var snap = new MetricsSnapshot();
            snap.CpuPercent = ReadCpu();
            ReadMemory(snap);
            ReadGpu(snap);
            ReadNetwork(snap);
            return snap;
        }

        private double ReadCpu()
        {
            FILETIME idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) return 0;

            ulong curIdle = idle.Value;
            ulong curKernel = kernel.Value;
            ulong curUser = user.Value;

            if (!_hasPrevCpu)
            {
                _prevIdle = curIdle;
                _prevKernel = curKernel;
                _prevUser = curUser;
                _hasPrevCpu = true;
                return 0;
            }

            ulong dIdle = curIdle - _prevIdle;
            ulong dKernel = curKernel - _prevKernel;
            ulong dUser = curUser - _prevUser;

            _prevIdle = curIdle;
            _prevKernel = curKernel;
            _prevUser = curUser;

            ulong total = dKernel + dUser;
            if (total == 0) return 0;
            double busy = (double)(total - dIdle) / total * 100.0;
            return Math.Max(0, Math.Min(100, busy));
        }

        private void ReadMemory(MetricsSnapshot snap)
        {
            var mem = new MEMORYSTATUSEX();
            if (!GlobalMemoryStatusEx(mem)) return;

            double totalGb = mem.ullTotalPhys / 1073741824.0;
            double availGb = mem.ullAvailPhys / 1073741824.0;
            double usedGb = Math.Max(0, totalGb - availGb);
            snap.RamTotalGb = totalGb;
            snap.RamUsedGb = usedGb;
            snap.RamPercent = totalGb > 0 ? Math.Max(0, Math.Min(100, usedGb / totalGb * 100.0)) : 0;
        }

        private void ReadGpu(MetricsSnapshot snap)
        {
            if (!_nvmlReady)
            {
                snap.GpuAvailable = false;
                return;
            }

            try
            {
                NvmlUtilization util;
                if (nvmlDeviceGetUtilizationRates(_nvmlDevice, out util) == 0)
                {
                    snap.GpuAvailable = true;
                    snap.GpuName = _gpuName;
                    snap.GpuPercent = Math.Max(0, Math.Min(100, util.gpu));
                }

                NvmlMemory mem;
                if (nvmlDeviceGetMemoryInfo(_nvmlDevice, out mem) == 0)
                {
                    snap.GpuVramUsedGb = mem.used / 1073741824.0;
                    snap.GpuVramTotalGb = mem.total / 1073741824.0;
                }

                uint temp;
                if (nvmlDeviceGetTemperature(_nvmlDevice, 0, out temp) == 0)
                    snap.GpuTempC = (int)temp;
            }
            catch
            {
                snap.GpuAvailable = false;
            }
        }

        private static bool IsPhysicalLike(NetworkInterface ni)
        {
            if (ni.OperationalStatus != OperationalStatus.Up) return false;
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                return false;

            string desc = (ni.Description ?? "").ToLowerInvariant();
            string name = (ni.Name ?? "").ToLowerInvariant();
            if (desc.Contains("hyper-v") || desc.Contains("virtualbox") ||
                desc.Contains("vmware") || desc.Contains("loopback") ||
                desc.Contains("tap-windows") || name.StartsWith("vethernet"))
                return false;

            return true;
        }

        private void ReadNetwork(MetricsSnapshot snap)
        {
            try
            {
                NetworkInterface[] all = NetworkInterface.GetAllNetworkInterfaces();
                long totalRx = 0;
                long totalTx = 0;
                long bestDelta = -1;
                string bestName = _cachedNicName;

                var activeIds = new HashSet<string>();

                foreach (NetworkInterface ni in all)
                {
                    if (!IsPhysicalLike(ni)) continue;

                    IPInterfaceStatistics stats;
                    try { stats = ni.GetIPStatistics(); }
                    catch { continue; }

                    long rx = stats.BytesReceived;
                    long tx = stats.BytesSent;
                    totalRx += rx;
                    totalTx += tx;
                    activeIds.Add(ni.Id);

                    long[] prev;
                    if (_nicPrev.TryGetValue(ni.Id, out prev))
                    {
                        long d = Math.Max(0, rx - prev[0]) + Math.Max(0, tx - prev[1]);
                        if (d > bestDelta)
                        {
                            bestDelta = d;
                            bestName = ni.Name;
                        }
                    }
                    else if (bestName.Length == 0 && (rx > 0 || tx > 0))
                    {
                        bestName = ni.Name;
                    }
                    _nicPrev[ni.Id] = new long[] { rx, tx };
                }

                // Prune disconnected NICs periodically
                if (++_nicCacheTick >= 15)
                {
                    _nicCacheTick = 0;
                    var stale = new List<string>();
                    foreach (string id in _nicPrev.Keys)
                        if (!activeIds.Contains(id)) stale.Add(id);
                    foreach (string id in stale) _nicPrev.Remove(id);
                }

                if (bestName.Length > 0) _cachedNicName = bestName;
                snap.ActiveNicName = _cachedNicName;

                double elapsedSec = _netWatch.Elapsed.TotalSeconds;
                if (!_hasPrevNet || elapsedSec <= 0.05)
                {
                    _prevRx = totalRx;
                    _prevTx = totalTx;
                    _hasPrevNet = true;
                    _netWatch.Restart();
                    return;
                }

                long dRx = totalRx - _prevRx;
                long dTx = totalTx - _prevTx;
                _prevRx = totalRx;
                _prevTx = totalTx;
                _netWatch.Restart();

                // Guard against counter resets / adapter changes
                if (dRx < 0) dRx = 0;
                if (dTx < 0) dTx = 0;

                snap.NetDownBytesPerSec = dRx / elapsedSec;
                snap.NetUpBytesPerSec = dTx / elapsedSec;
            }
            catch
            {
                snap.NetDownBytesPerSec = 0;
                snap.NetUpBytesPerSec = 0;
            }
        }

        public void Dispose()
        {
            if (_nvmlReady)
            {
                _nvmlReady = false;
                try { nvmlShutdown(); } catch { }
            }
        }
    }

    internal static class NativeMethods
    {
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_LAYERED = 0x00080000;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_HIDEWINDOW = 0x0080;
        public const uint SWP_NOOWNERZORDER = 0x0200;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("shell32.dll")]
        public static extern int SHQueryUserNotificationState(out int pquns);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        public static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);
        public const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;
    }

    public sealed class OverlayWindow : Window
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "SysPulse";

        private readonly AppSettings _settings;
        private readonly SystemMonitor _monitor;
        private readonly DispatcherTimer _metricsTimer;
        private readonly DispatcherTimer _dockTimer;
        private readonly WinForms.NotifyIcon _trayIcon;
        private IntPtr _trayIconHandle = IntPtr.Zero;

        private IntPtr _hwnd = IntPtr.Zero;
        private MetricsSnapshot _lastSnap = new MetricsSnapshot();

        // UI elements
        private Border _rootBorder;
        private Border _divider;
        private TextBlock _cpuLbl, _gpuLbl, _ramLbl;
        private TextBlock _cpuVal, _gpuVal, _ramVal;
        private TextBlock _upArrow, _downArrow, _upVal, _downVal;
        private WpfRect _cpuBarTrack, _gpuBarTrack, _ramBarTrack;
        private WpfRect _cpuBarFill, _gpuBarFill, _ramBarFill;
        private StackPanel _contentHost;

        // Drag state
        private bool _isDraggingTaskbar;
        private double _dragStartScreenX;
        private int _dragStartOffsetX;
        private bool _hiddenForFullscreen;
        private bool _isDark;

        // Theme palette
        private SolidColorBrush _bgBrush;
        private SolidColorBrush _bgHoverBrush;
        private SolidColorBrush _borderBrush;
        private SolidColorBrush _labelBrush;
        private SolidColorBrush _valueBrush;
        private SolidColorBrush _dividerBrush;
        private SolidColorBrush _trackBrush;
        private SolidColorBrush _accentNormal;
        private SolidColorBrush _accentWarn;
        private SolidColorBrush _accentHigh;
        private SolidColorBrush _upBrush;
        private SolidColorBrush _downBrush;

        private static readonly MediaFontFamily LabelFont = new MediaFontFamily("Segoe UI Variable Text, Segoe UI");
        private static readonly MediaFontFamily MonoFont = new MediaFontFamily("Cascadia Mono, Consolas, Lucida Console");

        // Tooltip elements
        private Border _tooltipBorder;
        private TextBlock _ttGpuLine, _ttCpuLine, _ttRamLine, _ttNetLine, _ttNicLine;

        public OverlayWindow(AppSettings settings)
        {
            _settings = settings;
            _monitor = new SystemMonitor();

            Title = "SysPulse";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Left = -10000;
            Top = -10000;

            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            BuildTooltip();
            BuildPalette();
            BuildUI();

            MouseEnter += (s, e) => { if (_rootBorder != null) _rootBorder.Background = _bgHoverBrush; };
            MouseLeave += (s, e) => { if (_rootBorder != null) _rootBorder.Background = _bgBrush; };
            MouseDoubleClick += (s, e) => { if (e.ChangedButton == MouseButton.Left) OpenTaskManager(); };
            MouseLeftButtonDown += OnLeftButtonDown;
            MouseMove += OnMouseMoveDrag;
            MouseLeftButtonUp += OnLeftButtonUp;
            MouseRightButtonUp += (s, e) =>
            {
                ShowContextMenuAtCursor();
                e.Handled = true;
            };

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            SizeChanged += (s, e) => { if (_settings.Mode == DisplayMode.Taskbar) RepositionOnTaskbar(); };
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            // System tray icon
            _trayIcon = new WinForms.NotifyIcon
            {
                Text = "SysPulse — System Metrics",
                Visible = true,
                Icon = CreateTrayIcon(IsDarkTheme())
            };
            _trayIcon.MouseUp += (s, e) =>
            {
                if (e.Button == WinForms.MouseButtons.Right)
                    ShowContextMenuAtCursor();
            };
            _trayIcon.DoubleClick += (s, e) => OpenTaskManager();

            _metricsTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(_settings.RefreshMs)
            };
            _metricsTimer.Tick += (s, e) => UpdateMetrics();

            _dockTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(450)
            };
            _dockTimer.Tick += (s, e) => MaintainPositionAndVisibility();
        }

        private void BuildTooltip()
        {
            var sp = new StackPanel { Orientation = MediaOrientation.Vertical };
            _ttCpuLine = MakeTooltipLine(true);
            _ttGpuLine = MakeTooltipLine(false);
            _ttRamLine = MakeTooltipLine(false);
            _ttNetLine = MakeTooltipLine(false);
            _ttNicLine = MakeTooltipLine(false);
            _ttNicLine.Opacity = 0.72;
            _ttNicLine.Margin = new Thickness(0, 2, 0, 0);

            sp.Children.Add(_ttCpuLine);
            sp.Children.Add(_ttGpuLine);
            sp.Children.Add(_ttRamLine);
            sp.Children.Add(_ttNetLine);
            sp.Children.Add(_ttNicLine);

            _tooltipBorder = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                Child = sp
            };

            var tt = new ToolTip
            {
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Content = _tooltipBorder,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Top,
                VerticalOffset = -6
            };
            ToolTipService.SetInitialShowDelay(this, 350);
            ToolTipService.SetShowDuration(this, 12000);
            ToolTip = tt;
        }

        private static TextBlock MakeTooltipLine(bool first)
        {
            return new TextBlock
            {
                FontFamily = MonoFont,
                FontSize = 11.5,
                Margin = first ? new Thickness(0) : new Thickness(0, 3, 0, 0)
            };
        }

        private bool IsDarkTheme()
        {
            if (_settings.Theme == ThemeMode.Dark) return true;
            if (_settings.Theme == ThemeMode.Light) return false;
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("SystemUsesLightTheme");
                        if (val is int) return ((int)val) == 0;
                    }
                }
            }
            catch { }
            return true;
        }

        private void BuildPalette()
        {
            _isDark = IsDarkTheme();
            if (_isDark)
            {
                _bgBrush = _settings.Mode == DisplayMode.Taskbar
                    ? new SolidColorBrush(MediaColor.FromArgb(140, 32, 34, 38))
                    : new SolidColorBrush(MediaColor.FromArgb(228, 28, 30, 34));
                _bgHoverBrush = new SolidColorBrush(MediaColor.FromArgb(205, 44, 47, 53));
                _borderBrush = new SolidColorBrush(MediaColor.FromArgb(52, 255, 255, 255));
                _labelBrush = new SolidColorBrush(MediaColor.FromArgb(185, 195, 200, 208));
                _valueBrush = new SolidColorBrush(MediaColor.FromArgb(245, 244, 246, 250));
                _dividerBrush = new SolidColorBrush(MediaColor.FromArgb(45, 255, 255, 255));
                _trackBrush = new SolidColorBrush(MediaColor.FromArgb(40, 255, 255, 255));
                _accentNormal = new SolidColorBrush(MediaColor.FromRgb(96, 205, 255));
                _accentWarn = new SolidColorBrush(MediaColor.FromRgb(245, 185, 66));
                _accentHigh = new SolidColorBrush(MediaColor.FromRgb(255, 107, 107));
                _upBrush = new SolidColorBrush(MediaColor.FromRgb(118, 214, 177));
                _downBrush = new SolidColorBrush(MediaColor.FromRgb(120, 192, 255));
            }
            else
            {
                _bgBrush = _settings.Mode == DisplayMode.Taskbar
                    ? new SolidColorBrush(MediaColor.FromArgb(155, 248, 249, 251))
                    : new SolidColorBrush(MediaColor.FromArgb(236, 248, 249, 252));
                _bgHoverBrush = new SolidColorBrush(MediaColor.FromArgb(225, 255, 255, 255));
                _borderBrush = new SolidColorBrush(MediaColor.FromArgb(30, 0, 0, 0));
                _labelBrush = new SolidColorBrush(MediaColor.FromArgb(190, 82, 89, 98));
                _valueBrush = new SolidColorBrush(MediaColor.FromArgb(245, 24, 28, 34));
                _dividerBrush = new SolidColorBrush(MediaColor.FromArgb(34, 0, 0, 0));
                _trackBrush = new SolidColorBrush(MediaColor.FromArgb(26, 0, 0, 0));
                _accentNormal = new SolidColorBrush(MediaColor.FromRgb(0, 103, 192));
                _accentWarn = new SolidColorBrush(MediaColor.FromRgb(193, 122, 0));
                _accentHigh = new SolidColorBrush(MediaColor.FromRgb(196, 43, 28));
                _upBrush = new SolidColorBrush(MediaColor.FromRgb(15, 123, 92));
                _downBrush = new SolidColorBrush(MediaColor.FromRgb(0, 103, 192));
            }

            if (_tooltipBorder != null)
            {
                _tooltipBorder.Background = _isDark
                    ? new SolidColorBrush(MediaColor.FromArgb(244, 30, 32, 36))
                    : new SolidColorBrush(MediaColor.FromArgb(248, 252, 253, 255));
                _tooltipBorder.BorderBrush = _borderBrush;
                foreach (var tb in new[] { _ttCpuLine, _ttGpuLine, _ttRamLine, _ttNetLine, _ttNicLine })
                    tb.Foreground = _valueBrush;
            }
        }

        private void BuildUI()
        {
            _contentHost = new StackPanel
            {
                VerticalAlignment = MediaVerticalAlignment.Center,
                HorizontalAlignment = MediaHorizontalAlignment.Center
            };

            if (_settings.Layout == LayoutMode.SingleLine)
                BuildSingleLineLayout();
            else
                BuildTwoRowLayout();

            _rootBorder = new Border
            {
                Background = _bgBrush,
                BorderBrush = _borderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(_settings.Mode == DisplayMode.Taskbar ? 6 : 10),
                Padding = _settings.Layout == LayoutMode.SingleLine
                    ? new Thickness(10, 4, 10, 4)
                    : new Thickness(10, 3, 10, 3),
                Child = _contentHost,
                SnapsToDevicePixels = true
            };

            Content = _rootBorder;
            ApplyMetricsToUI(_lastSnap);
        }

        private FrameworkElement CreateMetricCell(string label, out TextBlock lbl, out TextBlock val,
            out WpfRect track, out WpfRect fill, double valWidth, double barWidth, bool compact)
        {
            var outer = new StackPanel
            {
                Orientation = MediaOrientation.Vertical,
                VerticalAlignment = MediaVerticalAlignment.Center
            };

            var row = new StackPanel
            {
                Orientation = MediaOrientation.Horizontal,
                VerticalAlignment = MediaVerticalAlignment.Center
            };

            lbl = new TextBlock
            {
                Text = label,
                FontFamily = LabelFont,
                FontSize = compact ? 9.5 : 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = _labelBrush,
                VerticalAlignment = MediaVerticalAlignment.Center,
                Margin = new Thickness(0, 0, compact ? 3 : 4, 0)
            };

            val = new TextBlock
            {
                Text = "  0%",
                FontFamily = MonoFont,
                FontSize = compact ? 10.5 : 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = _valueBrush,
                Width = valWidth,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = MediaVerticalAlignment.Center
            };

            row.Children.Add(lbl);
            row.Children.Add(val);
            outer.Children.Add(row);

            var barGrid = new Grid
            {
                Height = 2,
                Margin = new Thickness(0, compact ? 1 : 2, 0, 0),
                HorizontalAlignment = MediaHorizontalAlignment.Stretch,
                Visibility = _settings.ShowUsageBars ? Visibility.Visible : Visibility.Collapsed
            };

            track = new WpfRect
            {
                RadiusX = 1,
                RadiusY = 1,
                Fill = _trackBrush,
                Height = 2,
                HorizontalAlignment = MediaHorizontalAlignment.Stretch
            };

            fill = new WpfRect
            {
                RadiusX = 1,
                RadiusY = 1,
                Fill = _accentNormal,
                Height = 2,
                Width = 0,
                HorizontalAlignment = MediaHorizontalAlignment.Left
            };

            barGrid.Children.Add(track);
            barGrid.Children.Add(fill);
            outer.Children.Add(barGrid);

            return outer;
        }

        private void BuildSingleLineLayout()
        {
            _contentHost.Orientation = MediaOrientation.Horizontal;

            var cpuCell = CreateMetricCell("CPU", out _cpuLbl, out _cpuVal, out _cpuBarTrack, out _cpuBarFill, 32, 56, false);
            var gpuCell = CreateMetricCell("GPU", out _gpuLbl, out _gpuVal, out _gpuBarTrack, out _gpuBarFill, 32, 56, false);
            var ramCell = CreateMetricCell("RAM", out _ramLbl, out _ramVal, out _ramBarTrack, out _ramBarFill, 32, 56, false);

            cpuCell.Margin = new Thickness(0, 0, 10, 0);
            gpuCell.Margin = new Thickness(0, 0, 10, 0);
            ramCell.Margin = new Thickness(0, 0, 10, 0);

            _divider = new Border
            {
                Width = 1,
                Height = 16,
                Background = _dividerBrush,
                VerticalAlignment = MediaVerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };

            var netRow = new StackPanel
            {
                Orientation = MediaOrientation.Horizontal,
                VerticalAlignment = MediaVerticalAlignment.Center
            };

            _downArrow = new TextBlock
            {
                Text = "↓",
                FontFamily = LabelFont,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = _downBrush,
                VerticalAlignment = MediaVerticalAlignment.Center,
                Margin = new Thickness(0, 0, 2, 0)
            };
            _downVal = new TextBlock
            {
                Text = "0 KB/s",
                FontFamily = MonoFont,
                FontSize = 11,
                Foreground = _valueBrush,
                Width = 58,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = MediaVerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };

            _upArrow = new TextBlock
            {
                Text = "↑",
                FontFamily = LabelFont,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = _upBrush,
                VerticalAlignment = MediaVerticalAlignment.Center,
                Margin = new Thickness(0, 0, 2, 0)
            };
            _upVal = new TextBlock
            {
                Text = "0 KB/s",
                FontFamily = MonoFont,
                FontSize = 11,
                Foreground = _valueBrush,
                Width = 58,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = MediaVerticalAlignment.Center
            };

            netRow.Children.Add(_downArrow);
            netRow.Children.Add(_downVal);
            netRow.Children.Add(_upArrow);
            netRow.Children.Add(_upVal);

            _contentHost.Children.Add(cpuCell);
            _contentHost.Children.Add(gpuCell);
            _contentHost.Children.Add(ramCell);
            _contentHost.Children.Add(_divider);
            _contentHost.Children.Add(netRow);
        }

        private void BuildTwoRowLayout()
        {
            _contentHost.Orientation = MediaOrientation.Vertical;

            var topRow = new StackPanel
            {
                Orientation = MediaOrientation.Horizontal,
                HorizontalAlignment = MediaHorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 3)
            };

            var cpuCell = CreateMetricCell("CPU", out _cpuLbl, out _cpuVal, out _cpuBarTrack, out _cpuBarFill, 29, 0, true);
            var gpuCell = CreateMetricCell("GPU", out _gpuLbl, out _gpuVal, out _gpuBarTrack, out _gpuBarFill, 29, 0, true);
            var ramCell = CreateMetricCell("RAM", out _ramLbl, out _ramVal, out _ramBarTrack, out _ramBarFill, 29, 0, true);

            cpuCell.Margin = new Thickness(0, 0, 10, 0);
            gpuCell.Margin = new Thickness(0, 0, 10, 0);

            topRow.Children.Add(cpuCell);
            topRow.Children.Add(gpuCell);
            topRow.Children.Add(ramCell);

            var bottomRow = new StackPanel
            {
                Orientation = MediaOrientation.Horizontal,
                HorizontalAlignment = MediaHorizontalAlignment.Center
            };

            _downArrow = new TextBlock
            {
                Text = "↓",
                FontFamily = LabelFont,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = _downBrush,
                VerticalAlignment = MediaVerticalAlignment.Center,
                Margin = new Thickness(0, 0, 2, 0)
            };
            _downVal = new TextBlock
            {
                Text = "0 KB/s",
                FontFamily = MonoFont,
                FontSize = 10,
                Foreground = _valueBrush,
                Width = 54,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = MediaVerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0)
            };

            _upArrow = new TextBlock
            {
                Text = "↑",
                FontFamily = LabelFont,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = _upBrush,
                VerticalAlignment = MediaVerticalAlignment.Center,
                Margin = new Thickness(0, 0, 2, 0)
            };
            _upVal = new TextBlock
            {
                Text = "0 KB/s",
                FontFamily = MonoFont,
                FontSize = 10,
                Foreground = _valueBrush,
                Width = 54,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = MediaVerticalAlignment.Center
            };

            bottomRow.Children.Add(_downArrow);
            bottomRow.Children.Add(_downVal);
            bottomRow.Children.Add(_upArrow);
            bottomRow.Children.Add(_upVal);

            _divider = null;
            _contentHost.Children.Add(topRow);
            _contentHost.Children.Add(bottomRow);
        }

        private void RebuildVisuals()
        {
            BuildPalette();
            BuildUI();
            if (_trayIcon != null)
            {
                var old = _trayIconHandle;
                _trayIcon.Icon = CreateTrayIcon(_isDark);
                if (old != IntPtr.Zero && old != _trayIconHandle)
                    NativeMethods.DestroyIcon(old);
            }
            UpdateLayout();
            ApplyClickThrough();
            if (_settings.Mode == DisplayMode.Taskbar)
                RepositionOnTaskbar();
            else
                RestoreFloatingPosition();
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            int ex = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            ex |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, ex);
            ApplyClickThrough();
        }

        private void ApplyClickThrough()
        {
            if (_hwnd == IntPtr.Zero) return;
            int ex = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            if (_settings.ClickThrough)
                ex |= NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_LAYERED;
            else
                ex &= ~NativeMethods.WS_EX_TRANSPARENT;
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, ex);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            UpdateLayout();
            if (_settings.Mode == DisplayMode.Taskbar)
                RepositionOnTaskbar();
            else
                RestoreFloatingPosition();

            UpdateMetrics();
            _metricsTimer.Start();
            _dockTimer.Start();
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (_settings.Theme == ThemeMode.Auto &&
                (e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Color))
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (IsDarkTheme() != _isDark) RebuildVisuals();
                }));
            }
        }

        private void UpdateMetrics()
        {
            _lastSnap = _monitor.Sample();
            ApplyMetricsToUI(_lastSnap);
        }

        private void ApplyMetricsToUI(MetricsSnapshot s)
        {
            if (_cpuVal == null) return;

            _cpuVal.Text = string.Format("{0,3:0}%", s.CpuPercent);
            _ramVal.Text = string.Format("{0,3:0}%", s.RamPercent);
            _gpuVal.Text = s.GpuAvailable ? string.Format("{0,3:0}%", s.GpuPercent) : " --%";

            SetBar(_cpuBarTrack, _cpuBarFill, s.CpuPercent);
            SetBar(_ramBarTrack, _ramBarFill, s.RamPercent);
            SetBar(_gpuBarTrack, _gpuBarFill, s.GpuAvailable ? s.GpuPercent : 0);

            _downVal.Text = FormatRate(s.NetDownBytesPerSec);
            _upVal.Text = FormatRate(s.NetUpBytesPerSec);

            // Rich hover tooltip
            _ttCpuLine.Text = string.Format("CPU   {0,5:0.0}%", s.CpuPercent);
            if (s.GpuAvailable)
            {
                string tempPart = s.GpuTempC >= 0 ? string.Format("  {0}°C", s.GpuTempC) : "";
                string vramPart = s.GpuVramTotalGb > 0
                    ? string.Format("  {0:0.0}/{1:0.0} GB", s.GpuVramUsedGb, s.GpuVramTotalGb)
                    : "";
                _ttGpuLine.Text = string.Format("GPU   {0,5:0.0}%{1}{2}", s.GpuPercent, vramPart, tempPart);
            }
            else
            {
                _ttGpuLine.Text = "GPU      N/A (NVML unavailable)";
            }

            _ttRamLine.Text = string.Format("RAM   {0,5:0.0}%  {1:0.0}/{2:0.0} GB",
                s.RamPercent, s.RamUsedGb, s.RamTotalGb);
            _ttNetLine.Text = string.Format("NET   ↓ {0}   ↑ {1}",
                FormatRate(s.NetDownBytesPerSec), FormatRate(s.NetUpBytesPerSec));
            _ttNicLine.Text = string.IsNullOrEmpty(s.ActiveNicName)
                ? "Adapter: (detecting...)"
                : "Adapter: " + s.ActiveNicName + (string.IsNullOrEmpty(s.GpuName) ? "" : "  |  " + s.GpuName);

            // Keep tray tooltip updated (WinForms limit is 63 chars)
            string trayTxt = string.Format("CPU {0:0}%  GPU {1}  RAM {2:0}%\n↓{3}  ↑{4}",
                s.CpuPercent,
                s.GpuAvailable ? string.Format("{0:0}%", s.GpuPercent) : "--",
                s.RamPercent,
                FormatRate(s.NetDownBytesPerSec),
                FormatRate(s.NetUpBytesPerSec));
            if (trayTxt.Length > 63) trayTxt = trayTxt.Substring(0, 63);
            if (_trayIcon != null) _trayIcon.Text = trayTxt;
        }

        private void SetBar(WpfRect track, WpfRect fill, double pct)
        {
            if (track == null || fill == null) return;
            double maxW = track.ActualWidth;
            if (maxW <= 0)
            {
                var parent = track.Parent as FrameworkElement;
                maxW = parent != null ? parent.ActualWidth : 52;
                if (double.IsNaN(maxW) || maxW <= 0) maxW = 52;
            }
            pct = Math.Max(0, Math.Min(100, pct));
            fill.Width = maxW * (pct / 100.0);
            fill.Fill = pct >= 90 ? _accentHigh : (pct >= 70 ? _accentWarn : _accentNormal);
        }

        private string FormatRate(double bytesPerSec)
        {
            if (_settings.NetUnit == NetUnitMode.Bits)
            {
                double bps = bytesPerSec * 8.0;
                if (bps < 1000) return string.Format("{0:0} bps", bps);
                if (bps < 1000000) return string.Format("{0:0} Kbps", bps / 1000.0);
                if (bps < 1000000000) return string.Format("{0:0.0} Mbps", bps / 1000000.0);
                return string.Format("{0:0.00} Gbps", bps / 1000000000.0);
            }

            if (bytesPerSec < 1024) return string.Format("{0:0} B/s", bytesPerSec);
            double kb = bytesPerSec / 1024.0;
            if (kb < 1000) return string.Format("{0:0} KB/s", kb);
            double mb = kb / 1024.0;
            if (mb < 1000) return string.Format("{0:0.0} MB/s", mb);
            return string.Format("{0:0.00} GB/s", mb / 1024.0);
        }

        private double GetDpiScaleX()
        {
            var src = PresentationSource.FromVisual(this);
            return (src != null && src.CompositionTarget != null)
                ? src.CompositionTarget.TransformToDevice.M11
                : 1.0;
        }

        private double GetDpiScaleY()
        {
            var src = PresentationSource.FromVisual(this);
            return (src != null && src.CompositionTarget != null)
                ? src.CompositionTarget.TransformToDevice.M22
                : 1.0;
        }

        private bool IsFullscreenOnPrimary()
        {
            try
            {
                int quns;
                if (NativeMethods.SHQueryUserNotificationState(out quns) == 0 &&
                    quns == NativeMethods.QUNS_RUNNING_D3D_FULL_SCREEN)
                    return true;

                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == _hwnd) return false;

                var cls = new StringBuilder(128);
                NativeMethods.GetClassName(fg, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" ||
                    c == "Progman" || c == "WorkerW")
                    return false;

                NativeMethods.RECT r;
                if (!NativeMethods.GetWindowRect(fg, out r)) return false;

                var primary = WinForms.Screen.PrimaryScreen.Bounds;
                return r.Left <= primary.Left &&
                       r.Top <= primary.Top &&
                       r.Right >= primary.Right &&
                       r.Bottom >= primary.Bottom;
            }
            catch { return false; }
        }

        private void MaintainPositionAndVisibility()
        {
            if (_hwnd == IntPtr.Zero) return;

            bool shouldHide = false;
            if (_settings.HideInFullscreen && IsFullscreenOnPrimary())
                shouldHide = true;

            if (_settings.Mode == DisplayMode.Taskbar)
            {
                IntPtr taskbar = NativeMethods.FindWindow("Shell_TrayWnd", null);
                if (taskbar == IntPtr.Zero || !NativeMethods.IsWindowVisible(taskbar))
                {
                    shouldHide = true;
                }
                else
                {
                    NativeMethods.RECT tbRect;
                    if (NativeMethods.GetWindowRect(taskbar, out tbRect))
                    {
                        var primary = WinForms.Screen.PrimaryScreen.Bounds;
                        // Taskbar auto-hidden off-screen
                        if (tbRect.Top >= primary.Bottom - 4)
                            shouldHide = true;
                    }
                }
            }

            if (shouldHide)
            {
                if (!_hiddenForFullscreen)
                {
                    _hiddenForFullscreen = true;
                    NativeMethods.SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, 0, 0,
                        NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE |
                        NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_HIDEWINDOW);
                }
                return;
            }

            if (_hiddenForFullscreen)
            {
                _hiddenForFullscreen = false;
                if (_settings.Mode == DisplayMode.Taskbar)
                    RepositionOnTaskbar();
                NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE |
                    NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            }

            if (_settings.Mode == DisplayMode.Taskbar)
                RepositionOnTaskbar();
            else
                NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE |
                    NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
        }

        private void RepositionOnTaskbar()
        {
            if (_hwnd == IntPtr.Zero || _hiddenForFullscreen) return;

            IntPtr taskbar = NativeMethods.FindWindow("Shell_TrayWnd", null);
            if (taskbar == IntPtr.Zero) return;

            NativeMethods.RECT tbRect;
            if (!NativeMethods.GetWindowRect(taskbar, out tbRect)) return;

            IntPtr notify = NativeMethods.FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
            NativeMethods.RECT notifyRect = new NativeMethods.RECT
            {
                Left = tbRect.Right - 200,
                Top = tbRect.Top,
                Right = tbRect.Right,
                Bottom = tbRect.Bottom
            };
            if (notify != IntPtr.Zero)
                NativeMethods.GetWindowRect(notify, out notifyRect);

            double dpiX = GetDpiScaleX();
            double dpiY = GetDpiScaleY();
            double logicalW = ActualWidth > 1 ? ActualWidth : DesiredSize.Width;
            double logicalH = ActualHeight > 1 ? ActualHeight : DesiredSize.Height;
            int winW = Math.Max(1, (int)Math.Round(logicalW * dpiX));
            int winH = Math.Max(1, (int)Math.Round(logicalH * dpiY));

            if (winW <= 1 || winH <= 1) return;

            int tbHeight = tbRect.Bottom - tbRect.Top;
            int offsetPx = (int)Math.Round(_settings.TaskbarOffsetX * dpiX);
            int targetX = notifyRect.Left - offsetPx - winW;
            int targetY = tbRect.Top + (tbHeight - winH) / 2;

            // Clamp inside taskbar horizontal bounds
            targetX = Math.Max(tbRect.Left + 8, Math.Min(notifyRect.Left - winW - 2, targetX));

            NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST,
                targetX, targetY, 0, 0,
                NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
        }

        private void RestoreFloatingPosition()
        {
            if (_hwnd == IntPtr.Zero) return;
            var primary = WinForms.Screen.PrimaryScreen.WorkingArea;
            double dpiX = GetDpiScaleX();
            double dpiY = GetDpiScaleY();
            int winW = Math.Max(1, (int)Math.Round(ActualWidth * dpiX));
            int winH = Math.Max(1, (int)Math.Round(ActualHeight * dpiY));

            int x, y;
            if (!double.IsNaN(_settings.FloatX) && !double.IsNaN(_settings.FloatY))
            {
                x = (int)_settings.FloatX;
                y = (int)_settings.FloatY;
            }
            else
            {
                x = primary.Right - winW - 24;
                y = primary.Bottom - winH - 18;
            }

            // Ensure position is on at least one screen
            bool visible = false;
            foreach (var scr in WinForms.Screen.AllScreens)
            {
                if (scr.Bounds.IntersectsWith(new System.Drawing.Rectangle(x, y, winW, winH)))
                {
                    visible = true;
                    break;
                }
            }
            if (!visible)
            {
                x = primary.Right - winW - 24;
                y = primary.Bottom - winH - 18;
            }

            NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST,
                x, y, 0, 0,
                NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
        }

        private void OnLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_settings.Mode == DisplayMode.Floating)
            {
                try
                {
                    DragMove();
                    NativeMethods.RECT r;
                    if (_hwnd != IntPtr.Zero && NativeMethods.GetWindowRect(_hwnd, out r))
                    {
                        _settings.FloatX = r.Left;
                        _settings.FloatY = r.Top;
                        _settings.Save();
                    }
                }
                catch { }
            }
            else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                _isDraggingTaskbar = true;
                _dragStartScreenX = WinForms.Cursor.Position.X;
                _dragStartOffsetX = _settings.TaskbarOffsetX;
                CaptureMouse();
            }
        }

        private void OnMouseMoveDrag(object sender, MouseEventArgs e)
        {
            if (!_isDraggingTaskbar) return;
            double dpiX = GetDpiScaleX();
            int curX = WinForms.Cursor.Position.X;
            double deltaLogical = (_dragStartScreenX - curX) / dpiX;
            _settings.TaskbarOffsetX = Math.Max(0, Math.Min(4000, _dragStartOffsetX + (int)Math.Round(deltaLogical)));
            RepositionOnTaskbar();
        }

        private void OnLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDraggingTaskbar)
            {
                _isDraggingTaskbar = false;
                ReleaseMouseCapture();
                _settings.Save();
            }
        }

        public static void SetStartupCommand(string commandLine)
        {
            StartupCommandOverride = commandLine;
        }

        public static string StartupCommandOverride = null;

        private bool IsStartupEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                    return key != null && key.GetValue(RunValueName) != null;
            }
            catch { return false; }
        }

        private void ToggleStartup()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return;
                    if (IsStartupEnabled())
                        key.DeleteValue(RunValueName, false);
                    else
                    {
                        string cmd = !string.IsNullOrEmpty(StartupCommandOverride)
                            ? StartupCommandOverride
                            : "\"" + Process.GetCurrentProcess().MainModule.FileName + "\"";
                        key.SetValue(RunValueName, cmd);
                    }
                }
            }
            catch { }
        }

        private void OpenTaskManager()
        {
            try { Process.Start("taskmgr.exe"); } catch { }
        }

        private void ShowContextMenuAtCursor()
        {
            var menu = new WinForms.ContextMenuStrip();
            menu.ShowCheckMargin = true;

            var title = new WinForms.ToolStripMenuItem("SysPulse") { Enabled = false };
            menu.Items.Add(title);
            menu.Items.Add(new WinForms.ToolStripSeparator());

            // Mode submenu
            var modeMenu = new WinForms.ToolStripMenuItem("Position");
            var mTaskbar = new WinForms.ToolStripMenuItem("Docked to Taskbar") { Checked = _settings.Mode == DisplayMode.Taskbar };
            mTaskbar.Click += (s, e) => { _settings.Mode = DisplayMode.Taskbar; _settings.Save(); RebuildVisuals(); };
            var mFloat = new WinForms.ToolStripMenuItem("Floating (Drag Anywhere)") { Checked = _settings.Mode == DisplayMode.Floating };
            mFloat.Click += (s, e) => { _settings.Mode = DisplayMode.Floating; _settings.Save(); RebuildVisuals(); };
            modeMenu.DropDownItems.Add(mTaskbar);
            modeMenu.DropDownItems.Add(mFloat);
            modeMenu.DropDownItems.Add(new WinForms.ToolStripSeparator());
            var mReset = new WinForms.ToolStripMenuItem("Reset Position");
            mReset.Click += (s, e) =>
            {
                _settings.TaskbarOffsetX = 10;
                _settings.FloatX = double.NaN;
                _settings.FloatY = double.NaN;
                _settings.Save();
                if (_settings.Mode == DisplayMode.Taskbar) RepositionOnTaskbar();
                else RestoreFloatingPosition();
            };
            modeMenu.DropDownItems.Add(mReset);
            menu.Items.Add(modeMenu);

            // Layout submenu
            var layoutMenu = new WinForms.ToolStripMenuItem("Layout");
            var lSingle = new WinForms.ToolStripMenuItem("Single-Line") { Checked = _settings.Layout == LayoutMode.SingleLine };
            lSingle.Click += (s, e) => { _settings.Layout = LayoutMode.SingleLine; _settings.Save(); RebuildVisuals(); };
            var lTwo = new WinForms.ToolStripMenuItem("Two-Row Compact") { Checked = _settings.Layout == LayoutMode.TwoRow };
            lTwo.Click += (s, e) => { _settings.Layout = LayoutMode.TwoRow; _settings.Save(); RebuildVisuals(); };
            layoutMenu.DropDownItems.Add(lSingle);
            layoutMenu.DropDownItems.Add(lTwo);
            menu.Items.Add(layoutMenu);

            // Theme submenu
            var themeMenu = new WinForms.ToolStripMenuItem("Theme");
            foreach (ThemeMode tm in new[] { ThemeMode.Auto, ThemeMode.Light, ThemeMode.Dark })
            {
                var modeCopy = tm;
                var item = new WinForms.ToolStripMenuItem(tm == ThemeMode.Auto ? "Match Windows" : tm.ToString())
                {
                    Checked = _settings.Theme == tm
                };
                item.Click += (s, e) => { _settings.Theme = modeCopy; _settings.Save(); RebuildVisuals(); };
                themeMenu.DropDownItems.Add(item);
            }
            menu.Items.Add(themeMenu);

            // Network unit submenu
            var netMenu = new WinForms.ToolStripMenuItem("Network Units");
            var uBytes = new WinForms.ToolStripMenuItem("Bytes (KB/s, MB/s)") { Checked = _settings.NetUnit == NetUnitMode.Bytes };
            uBytes.Click += (s, e) => { _settings.NetUnit = NetUnitMode.Bytes; _settings.Save(); ApplyMetricsToUI(_lastSnap); };
            var uBits = new WinForms.ToolStripMenuItem("Bits (Kbps, Mbps)") { Checked = _settings.NetUnit == NetUnitMode.Bits };
            uBits.Click += (s, e) => { _settings.NetUnit = NetUnitMode.Bits; _settings.Save(); ApplyMetricsToUI(_lastSnap); };
            netMenu.DropDownItems.Add(uBytes);
            netMenu.DropDownItems.Add(uBits);
            menu.Items.Add(netMenu);

            // Refresh rate submenu
            var rateMenu = new WinForms.ToolStripMenuItem("Refresh Rate");
            foreach (int ms in new[] { 500, 1000, 2000 })
            {
                int msCopy = ms;
                var item = new WinForms.ToolStripMenuItem(ms == 500 ? "0.5s (Fast)" : (ms == 1000 ? "1s (Default)" : "2s (Eco)"))
                {
                    Checked = _settings.RefreshMs == ms
                };
                item.Click += (s, e) =>
                {
                    _settings.RefreshMs = msCopy;
                    _metricsTimer.Interval = TimeSpan.FromMilliseconds(msCopy);
                    _settings.Save();
                };
                rateMenu.DropDownItems.Add(item);
            }
            menu.Items.Add(rateMenu);

            menu.Items.Add(new WinForms.ToolStripSeparator());

            var barsItem = new WinForms.ToolStripMenuItem("Show Usage Bars") { Checked = _settings.ShowUsageBars };
            barsItem.Click += (s, e) => { _settings.ShowUsageBars = !_settings.ShowUsageBars; _settings.Save(); RebuildVisuals(); };
            menu.Items.Add(barsItem);

            var fsItem = new WinForms.ToolStripMenuItem("Hide in Fullscreen") { Checked = _settings.HideInFullscreen };
            fsItem.Click += (s, e) => { _settings.HideInFullscreen = !_settings.HideInFullscreen; _settings.Save(); MaintainPositionAndVisibility(); };
            menu.Items.Add(fsItem);

            var ctItem = new WinForms.ToolStripMenuItem("Click-Through (Lock)") { Checked = _settings.ClickThrough };
            ctItem.Click += (s, e) => { _settings.ClickThrough = !_settings.ClickThrough; _settings.Save(); ApplyClickThrough(); };
            menu.Items.Add(ctItem);

            var startupItem = new WinForms.ToolStripMenuItem("Start with Windows") { Checked = IsStartupEnabled() };
            startupItem.Click += (s, e) => ToggleStartup();
            menu.Items.Add(startupItem);

            menu.Items.Add(new WinForms.ToolStripSeparator());

            var tmItem = new WinForms.ToolStripMenuItem("Open Task Manager");
            tmItem.Click += (s, e) => OpenTaskManager();
            menu.Items.Add(tmItem);

            var exitItem = new WinForms.ToolStripMenuItem("Exit");
            exitItem.Click += (s, e) => WpfApplication.Current.Shutdown();
            menu.Items.Add(exitItem);

            var pos = WinForms.Cursor.Position;
            menu.Show(pos);
        }

        private System.Drawing.Icon CreateTrayIcon(bool dark)
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);

                var bg = dark ? System.Drawing.Color.FromArgb(235, 36, 40, 46) : System.Drawing.Color.FromArgb(240, 240, 244, 250);
                var border = dark ? System.Drawing.Color.FromArgb(140, 255, 255, 255) : System.Drawing.Color.FromArgb(120, 0, 0, 0);
                var bar1 = dark ? System.Drawing.Color.FromArgb(96, 205, 255) : System.Drawing.Color.FromArgb(0, 103, 192);
                var bar2 = dark ? System.Drawing.Color.FromArgb(118, 214, 177) : System.Drawing.Color.FromArgb(15, 123, 92);

                using (var path = RoundedRect(new System.Drawing.Rectangle(2, 2, 28, 28), 7))
                using (var fill = new SolidBrush(bg))
                using (var pen = new System.Drawing.Pen(border, 1.5f))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(pen, path);
                }

                // Minimal 3-bar pulse glyph
                using (var b1 = new SolidBrush(bar1))
                using (var b2 = new SolidBrush(bar2))
                {
                    g.FillRectangle(b1, 7, 15, 4, 10);
                    g.FillRectangle(b1, 14, 9, 4, 16);
                    g.FillRectangle(b2, 21, 12, 4, 13);
                }

                IntPtr hIcon = bmp.GetHicon();
                _trayIconHandle = hIcon;
                return System.Drawing.Icon.FromHandle(hIcon);
            }
        }

        private static GraphicsPath RoundedRect(System.Drawing.Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void OnClosed(EventArgs e)
        {
            _metricsTimer.Stop();
            _dockTimer.Stop();
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            if (_trayIconHandle != IntPtr.Zero)
                NativeMethods.DestroyIcon(_trayIconHandle);
            _monitor.Dispose();
            base.OnClosed(e);
        }
    }

    public static class Program
    {
        public static void Run(string startupCommand)
        {
            OverlayWindow.StartupCommandOverride = startupCommand;
            try { NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); }
            catch { }

            bool createdNew;
            using (var mutex = new Mutex(true, "Local\\SysPulse_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew) return;

                string pidPath = System.IO.Path.Combine(AppSettings.SettingsDir, "syspulse.pid");
                try
                {
                    if (!Directory.Exists(AppSettings.SettingsDir))
                        Directory.CreateDirectory(AppSettings.SettingsDir);
                    File.WriteAllText(pidPath, Process.GetCurrentProcess().Id.ToString());
                }
                catch { }

                try
                {
                    var app = WpfApplication.Current ?? new WpfApplication();
                    app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    var settings = AppSettings.Load();
                    var win = new OverlayWindow(settings);
                    win.Show();
                    app.Run();
                }
                finally
                {
                    try { if (File.Exists(pidPath)) File.Delete(pidPath); } catch { }
                }
            }
        }

        [STAThread]
        public static void Main()
        {
            Run(null);
        }
    }
}
