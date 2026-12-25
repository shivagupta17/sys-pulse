// SysPulse — Minimalist Windows 11 System Metrics Overlay
// Monitors CPU (usage + temp), GPU (NVML usage + temp), RAM, and Network Upload/Download speed.
// Zero third-party dependencies, zero explorer.exe injection. Built with .NET Framework csc.exe.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Management;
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
    public enum TempUnitMode { Celsius, Fahrenheit }

    public sealed class AppSettings
    {
        public DisplayMode Mode = DisplayMode.Taskbar;
        public LayoutMode Layout = LayoutMode.SingleLine;
        public ThemeMode Theme = ThemeMode.Auto;
        public NetUnitMode NetUnit = NetUnitMode.Bytes;
        public TempUnitMode CpuTempUnit = TempUnitMode.Celsius;
        public TempUnitMode GpuTempUnit = TempUnitMode.Celsius;
        public bool ShowCpuUsage = true;
        public bool ShowCpuTemp = false;
        public bool ShowGpuUsage = true;
        public bool ShowGpuTemp = false;
        public bool ShowRamUsage = true;
        public bool ShowFps = false;
        public bool ShowNetDown = true;
        public bool ShowNetUp = true;
        public int RefreshMs = 1000;
        public bool HideInFullscreen = true;
        public bool ClickThrough = false;
        public bool ShowUsageBars = true;
        public string TargetScreen = "Primary";
        public int TaskbarOffsetX = 10;
        public double FloatX = double.NaN;
        public double FloatY = double.NaN;

        public int VisibleMetricCount
        {
            get
            {
                int n = 0;
                if (ShowCpuUsage) n++;
                if (ShowCpuTemp) n++;
                if (ShowGpuUsage) n++;
                if (ShowGpuTemp) n++;
                if (ShowRamUsage) n++;
                if (ShowFps) n++;
                if (ShowNetDown) n++;
                if (ShowNetUp) n++;
                return n;
            }
        }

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
                        case "CpuTempUnit":
                            Enum.TryParse(val, true, out s.CpuTempUnit);
                            break;
                        case "GpuTempUnit":
                            Enum.TryParse(val, true, out s.GpuTempUnit);
                            break;
                        case "ShowCpuUsage":
                            bool scu;
                            if (bool.TryParse(val, out scu)) s.ShowCpuUsage = scu;
                            break;
                        case "ShowCpuTemp":
                            bool sct;
                            if (bool.TryParse(val, out sct)) s.ShowCpuTemp = sct;
                            break;
                        case "ShowGpuUsage":
                            bool sgu;
                            if (bool.TryParse(val, out sgu)) s.ShowGpuUsage = sgu;
                            break;
                        case "ShowGpuTemp":
                            bool sgt;
                            if (bool.TryParse(val, out sgt)) s.ShowGpuTemp = sgt;
                            break;
                        case "ShowRamUsage":
                            bool sru;
                            if (bool.TryParse(val, out sru)) s.ShowRamUsage = sru;
                            break;
                        case "ShowFps":
                            bool sfp;
                            if (bool.TryParse(val, out sfp)) s.ShowFps = sfp;
                            break;
                        case "ShowNetDown":
                            bool snd;
                            if (bool.TryParse(val, out snd)) s.ShowNetDown = snd;
                            break;
                        case "ShowNetUp":
                            bool snu;
                            if (bool.TryParse(val, out snu)) s.ShowNetUp = snu;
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
                        case "TargetScreen":
                            if (!string.IsNullOrEmpty(val)) s.TargetScreen = val;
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
            if (s.VisibleMetricCount == 0)
            {
                s.ShowCpuUsage = true;
                s.ShowGpuUsage = true;
                s.ShowRamUsage = true;
                s.ShowNetDown = true;
                s.ShowNetUp = true;
            }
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
                sb.AppendLine("CpuTempUnit=" + CpuTempUnit);
                sb.AppendLine("GpuTempUnit=" + GpuTempUnit);
                sb.AppendLine("ShowCpuUsage=" + ShowCpuUsage);
                sb.AppendLine("ShowCpuTemp=" + ShowCpuTemp);
                sb.AppendLine("ShowGpuUsage=" + ShowGpuUsage);
                sb.AppendLine("ShowGpuTemp=" + ShowGpuTemp);
                sb.AppendLine("ShowRamUsage=" + ShowRamUsage);
                sb.AppendLine("ShowFps=" + ShowFps);
                sb.AppendLine("ShowNetDown=" + ShowNetDown);
                sb.AppendLine("ShowNetUp=" + ShowNetUp);
                sb.AppendLine("RefreshMs=" + RefreshMs);
                sb.AppendLine("HideInFullscreen=" + HideInFullscreen);
                sb.AppendLine("ClickThrough=" + ClickThrough);
                sb.AppendLine("ShowUsageBars=" + ShowUsageBars);
                sb.AppendLine("TargetScreen=" + (string.IsNullOrEmpty(TargetScreen) ? "Primary" : TargetScreen));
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
        public double CpuTempC = double.NaN;
        public string CpuTempSource = "";
        public double RamPercent;
        public double RamUsedGb;
        public double RamTotalGb;
        public double GpuPercent;
        public bool GpuAvailable;
        public string GpuName = "";
        public double GpuVramUsedGb;
        public double GpuVramTotalGb;
        public double GpuTempC = double.NaN;
        public double Fps = double.NaN;
        public string FpsSource = "";
        public string FpsStatus = "";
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

        // CPU temperature background polling state
        private int _cpuTempPolling;
        private double _cachedCpuTempC = double.NaN;
        private string _cachedCpuTempSource = "";
        private string _activeCpuTempBackend = null; // null = undiscovered, "none" = unavailable
        private long _nextCpuTempPollTicks;
        private readonly object _cpuTempLock = new object();
        private volatile bool _disposed;

        private readonly FpsMonitor _fpsMonitor = new FpsMonitor();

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

        public void SetFpsEnabled(bool enabled)
        {
            _fpsMonitor.SetEnabled(enabled);
        }

        public MetricsSnapshot Sample()
        {
            var snap = new MetricsSnapshot();
            snap.CpuPercent = ReadCpu();
            ReadCpuTemp(snap);
            ReadMemory(snap);
            ReadGpu(snap);
            _fpsMonitor.Populate(snap);
            ReadNetwork(snap);
            return snap;
        }

        public void RequestCpuTempRefreshNow()
        {
            Interlocked.Exchange(ref _nextCpuTempPollTicks, 0);
            TryScheduleCpuTempPoll();
        }

        private void ReadCpuTemp(MetricsSnapshot snap)
        {
            lock (_cpuTempLock)
            {
                snap.CpuTempC = _cachedCpuTempC;
                snap.CpuTempSource = _cachedCpuTempSource;
            }
            TryScheduleCpuTempPoll();
        }

        private void TryScheduleCpuTempPoll()
        {
            if (_disposed) return;
            long now = Stopwatch.GetTimestamp();
            long next = Interlocked.Read(ref _nextCpuTempPollTicks);
            if (now < next) return;
            if (Interlocked.CompareExchange(ref _cpuTempPolling, 1, 0) != 0) return;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (_disposed) return;
                    double tempC;
                    string source;
                    bool ok = QueryCpuTemperature(out tempC, out source);

                    lock (_cpuTempLock)
                    {
                        if (ok)
                        {
                            _cachedCpuTempC = tempC;
                            _cachedCpuTempSource = source;
                        }
                        else
                        {
                            _cachedCpuTempC = double.NaN;
                            _cachedCpuTempSource = "";
                        }
                    }

                    // Poll every 2s when a sensor is active; retry discovery every 30s if absent.
                    double waitSec = ok ? 2.0 : 30.0;
                    Interlocked.Exchange(ref _nextCpuTempPollTicks,
                        Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * waitSec));
                }
                catch
                {
                    lock (_cpuTempLock)
                    {
                        _cachedCpuTempC = double.NaN;
                        _cachedCpuTempSource = "";
                    }
                    Interlocked.Exchange(ref _nextCpuTempPollTicks,
                        Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * 30.0));
                }
                finally
                {
                    Interlocked.Exchange(ref _cpuTempPolling, 0);
                }
            });
        }

        private bool QueryCpuTemperature(out double tempC, out string source)
        {
            tempC = double.NaN;
            source = "";

            string backend = _activeCpuTempBackend;
            if (!string.IsNullOrEmpty(backend) && backend != "none")
            {
                if (TryQueryCpuTempBackend(backend, out tempC, out source))
                    return true;
                // Active backend stopped responding (e.g. LHM closed) — rediscover
                _activeCpuTempBackend = null;
            }

            string[] order = { "lhm", "ohm", "perf", "acpi" };
            foreach (string candidate in order)
            {
                if (TryQueryCpuTempBackend(candidate, out tempC, out source))
                {
                    _activeCpuTempBackend = candidate;
                    return true;
                }
            }

            _activeCpuTempBackend = "none";
            return false;
        }

        private static bool TryQueryCpuTempBackend(string backend, out double tempC, out string source)
        {
            switch (backend)
            {
                case "lhm":
                    return TryQueryHardwareMonitorWmi(@"root\LibreHardwareMonitor", "LHM", out tempC, out source);
                case "ohm":
                    return TryQueryHardwareMonitorWmi(@"root\OpenHardwareMonitor", "OHM", out tempC, out source);
                case "perf":
                    return TryQueryPerfThermalZone(out tempC, out source);
                case "acpi":
                    return TryQueryAcpiThermalZone(out tempC, out source);
                default:
                    tempC = double.NaN;
                    source = "";
                    return false;
            }
        }

        private static bool TryQueryHardwareMonitorWmi(string wmiNamespace, string label, out double tempC, out string source)
        {
            tempC = double.NaN;
            source = "";
            try
            {
                var scope = new ManagementScope(wmiNamespace);
                scope.Connect();
                var query = new ObjectQuery("SELECT Name, Parent, Value FROM Sensor WHERE SensorType='Temperature'");
                using (var searcher = new ManagementObjectSearcher(scope, query))
                using (var results = searcher.Get())
                {
                    int bestRank = int.MaxValue;
                    double bestVal = double.NaN;
                    foreach (ManagementObject obj in results)
                    {
                        using (obj)
                        {
                            string name = (obj["Name"] as string ?? "").ToLowerInvariant();
                            string parent = (obj["Parent"] as string ?? "").ToLowerInvariant();
                            bool isCpuParent = parent.Contains("cpu") || parent.Contains("amdcpu") || parent.Contains("intelcpu");
                            if (!isCpuParent && !name.Contains("cpu")) continue;

                            object rawVal = obj["Value"];
                            if (rawVal == null) continue;
                            double val = Convert.ToDouble(rawVal, CultureInfo.InvariantCulture);
                            if (val < 5 || val > 125) continue;

                            int rank = 100;
                            if (name.Contains("tctl/tdie") || name.Contains("cpu package") || name.Contains("package"))
                                rank = 1;
                            else if (name.Contains("tdie") || name.Contains("tctl"))
                                rank = 2;
                            else if (name.Contains("core average") || name.Contains("core max"))
                                rank = 3;
                            else if (isCpuParent && name.Contains("core"))
                                rank = 4;
                            else if (isCpuParent)
                                rank = 10;

                            if (rank < bestRank)
                            {
                                bestRank = rank;
                                bestVal = val;
                            }
                        }
                    }

                    if (!double.IsNaN(bestVal))
                    {
                        tempC = bestVal;
                        source = label;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool TryQueryPerfThermalZone(out double tempC, out string source)
        {
            tempC = double.NaN;
            source = "";
            try
            {
                var scope = new ManagementScope(@"root\cimv2");
                scope.Connect();
                var query = new ObjectQuery("SELECT HighPrecisionTemperature, Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation");
                using (var searcher = new ManagementObjectSearcher(scope, query))
                using (var results = searcher.Get())
                {
                    double maxValid = double.NaN;
                    foreach (ManagementObject obj in results)
                    {
                        using (obj)
                        {
                            double candidate = double.NaN;
                            object hp = obj["HighPrecisionTemperature"];
                            object tp = obj["Temperature"];
                            if (hp != null)
                            {
                                double k10 = Convert.ToDouble(hp, CultureInfo.InvariantCulture);
                                if (k10 > 2000) candidate = (k10 / 10.0) - 273.15;
                            }
                            if (double.IsNaN(candidate) && tp != null)
                            {
                                double k = Convert.ToDouble(tp, CultureInfo.InvariantCulture);
                                if (k > 200) candidate = k - 273.15;
                            }
                            if (!double.IsNaN(candidate) && candidate >= 5 && candidate <= 125)
                            {
                                if (double.IsNaN(maxValid) || candidate > maxValid)
                                    maxValid = candidate;
                            }
                        }
                    }
                    if (!double.IsNaN(maxValid))
                    {
                        tempC = maxValid;
                        source = "ThermalZone";
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool TryQueryAcpiThermalZone(out double tempC, out string source)
        {
            tempC = double.NaN;
            source = "";
            try
            {
                var scope = new ManagementScope(@"root\wmi");
                scope.Connect();
                var query = new ObjectQuery("SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
                using (var searcher = new ManagementObjectSearcher(scope, query))
                using (var results = searcher.Get())
                {
                    double maxValid = double.NaN;
                    foreach (ManagementObject obj in results)
                    {
                        using (obj)
                        {
                            object raw = obj["CurrentTemperature"];
                            if (raw == null) continue;
                            double k10 = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                            if (k10 <= 2000) continue;
                            double c = (k10 / 10.0) - 273.15;
                            if (c >= 5 && c <= 125)
                            {
                                if (double.IsNaN(maxValid) || c > maxValid)
                                    maxValid = c;
                            }
                        }
                    }
                    if (!double.IsNaN(maxValid))
                    {
                        tempC = maxValid;
                        source = "ACPI";
                        return true;
                    }
                }
            }
            catch { }
            return false;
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
                    snap.GpuTempC = temp;
                else
                    snap.GpuTempC = double.NaN;
            }
            catch
            {
                snap.GpuAvailable = false;
                snap.GpuTempC = double.NaN;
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
            _disposed = true;
            _fpsMonitor.Dispose();
            if (_nvmlReady)
            {
                _nvmlReady = false;
                try { nvmlShutdown(); } catch { }
            }
        }
    }

    // Zero-injection game FPS reader:
    //  1. RTSS Shared Memory (RTSSSharedMemoryV2) — works non-elevated when MSI Afterburner/RTSS is running.
    //  2. Native DXGI / D3D9 ETW Present_Start events — works with zero third-party tools when elevated
    //     or when the user is a member of "Performance Log Users".
    internal sealed class FpsMonitor : IDisposable
    {
        private const string EtwSessionName = "SysPulse_FPS_ETW";
        private static readonly Guid DxgiProviderGuid = new Guid("ca11c036-0102-4a2d-a6ad-f03cfed5d3c9");
        private static readonly Guid D3d9ProviderGuid = new Guid("783aca0a-790e-4d7f-8451-aa850511c6b9");

        private const uint FILE_MAP_READ = 0x0004;
        private const uint RTSS_SIGNATURE = 0x52545353; // 'RTSS'
        private const uint WNODE_FLAG_TRACED_GUID = 0x00020000;
        private const uint EVENT_TRACE_REAL_TIME_MODE = 0x00000100;
        private const uint EVENT_TRACE_CONTROL_STOP = 1;
        private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
        private const uint PROCESS_TRACE_MODE_REAL_TIME = 0x00000100;
        private const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
        private const ulong INVALID_TRACEHANDLE = ulong.MaxValue;
        private const int ERROR_SUCCESS = 0;
        private const int ERROR_ACCESS_DENIED = 5;
        private const int ERROR_ALREADY_EXISTS = 183;
        private const int EVENT_ID_DXGI_PRESENT_START = 42;
        private const int EVENT_ID_D3D9_PRESENT_START = 1;

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate void EventRecordCallback(IntPtr eventRecord);

        [StructLayout(LayoutKind.Sequential)]
        private struct WNODE_HEADER
        {
            public uint BufferSize;
            public uint ProviderId;
            public ulong HistoricalContext;
            public long TimeStamp;
            public Guid Guid;
            public uint ClientContext;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_TRACE_PROPERTIES
        {
            public WNODE_HEADER Wnode;
            public uint BufferSize;
            public uint MinimumBuffers;
            public uint MaximumBuffers;
            public uint MaximumFileSize;
            public uint LogFileMode;
            public uint FlushTimer;
            public uint EnableFlags;
            public int AgeLimit;
            public uint NumberOfBuffers;
            public uint FreeBuffers;
            public uint EventsLost;
            public uint BuffersWritten;
            public uint LogBuffersLost;
            public uint RealTimeBuffersLost;
            public IntPtr LoggerThreadId;
            public uint LogFileNameOffset;
            public uint LoggerNameOffset;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_TRACE_HEADER
        {
            public ushort Size;
            public ushort FieldTypeFlags;
            public uint Version;
            public uint ThreadId;
            public uint ProcessId;
            public long TimeStamp;
            public Guid Guid;
            public uint KernelTime;
            public uint UserTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_TRACE
        {
            public EVENT_TRACE_HEADER Header;
            public uint InstanceId;
            public uint ParentInstanceId;
            public Guid ParentGuid;
            public IntPtr MofData;
            public uint MofLength;
            public uint ClientContext;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEMTIME
        {
            public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct TIME_ZONE_INFORMATION
        {
            public int Bias;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public ushort[] StandardName;
            public SYSTEMTIME StandardDate;
            public int StandardBias;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public ushort[] DaylightName;
            public SYSTEMTIME DaylightDate;
            public int DaylightBias;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TRACE_LOGFILE_HEADER
        {
            public uint BufferSize;
            public uint Version;
            public uint ProviderVersion;
            public uint NumberOfProcessors;
            public long EndTime;
            public uint TimerResolution;
            public uint MaximumFileSize;
            public uint LogFileMode;
            public uint BuffersWritten;
            public Guid LogInstanceGuid;
            public IntPtr LoggerName;
            public IntPtr LogFileName;
            public TIME_ZONE_INFORMATION TimeZone;
            public long BootTime;
            public long PerfFreq;
            public long StartTime;
            public uint ReservedFlags;
            public uint BuffersLost;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_TRACE_LOGFILEW
        {
            public IntPtr LogFileName;
            public IntPtr LoggerName;
            public long CurrentTime;
            public uint BuffersRead;
            public uint ProcessTraceMode;
            public EVENT_TRACE CurrentEvent;
            public TRACE_LOGFILE_HEADER LogfileHeader;
            public IntPtr BufferCallback;
            public uint BufferSize;
            public uint Filled;
            public uint EventsLost;
            public IntPtr EventRecordCallback;
            public uint IsKernelTrace;
            public IntPtr Context;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr OpenFileMapping(uint dwDesiredAccess, bool bInheritHandle, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr MapViewOfFile(IntPtr hFileMappingObject, uint dwDesiredAccess, uint dwFileOffsetHigh, uint dwFileOffsetLow, UIntPtr dwNumberOfBytesToMap);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool UnmapViewOfFile(IntPtr lpBaseAddress);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int StartTraceW(out ulong sessionHandle, string instanceName, IntPtr properties);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int ControlTraceW(ulong sessionHandle, string instanceName, IntPtr properties, uint controlCode);

        [DllImport("advapi32.dll")]
        private static extern int EnableTraceEx2(ulong traceHandle, ref Guid providerId, uint controlCode, byte level, ulong matchAnyKeyword, ulong matchAllKeyword, uint timeout, IntPtr enableParameters);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern ulong OpenTraceW(ref EVENT_TRACE_LOGFILEW logfile);

        [DllImport("advapi32.dll")]
        private static extern int ProcessTrace([In] ulong[] handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

        [DllImport("advapi32.dll")]
        private static extern int CloseTrace(ulong traceHandle);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        private readonly object _lock = new object();
        private readonly Dictionary<uint, Queue<long>> _frameTicks = new Dictionary<uint, Queue<long>>();
        private readonly HashSet<uint> _ignoredPids = new HashSet<uint>();
        private readonly uint _ownPid = (uint)Process.GetCurrentProcess().Id;

        private bool _enabled;
        private volatile bool _disposed;
        private bool _etwRunning;
        private bool _etwAccessDenied;
        private long _nextEtwRetryTicks;
        private ulong _sessionHandle;
        private ulong _traceHandle = INVALID_TRACEHANDLE;
        private Thread _etwThread;
        private EventRecordCallback _etwCallback;
        private string _etwStatus = "";
        private uint _lastActiveGamePid;
        private int _pruneCounter;

        public void SetEnabled(bool enabled)
        {
            lock (_lock)
            {
                if (_disposed) return;
                if (_enabled == enabled) return;
                _enabled = enabled;
                if (enabled)
                {
                    _etwAccessDenied = false;
                    _nextEtwRetryTicks = 0;
                    TryStartEtwLocked();
                }
                else
                {
                    StopEtwLocked();
                    _frameTicks.Clear();
                    _lastActiveGamePid = 0;
                    _etwStatus = "";
                }
            }
        }

        public void Populate(MetricsSnapshot snap)
        {
            bool enabled;
            lock (_lock) { enabled = _enabled && !_disposed; }
            if (!enabled)
            {
                snap.Fps = double.NaN;
                snap.FpsSource = "";
                snap.FpsStatus = "off";
                return;
            }

            uint fgPid = GetForegroundPid();

            // 1. Prefer RTSS Shared Memory (works non-elevated with MSI Afterburner / RTSS).
            double rtssFps;
            if (TryReadRtss(fgPid, out rtssFps))
            {
                snap.Fps = rtssFps;
                snap.FpsSource = "RTSS";
                snap.FpsStatus = "";
                return;
            }

            // 2. Otherwise use native DXGI / D3D9 ETW Present_Start events.
            lock (_lock)
            {
                if (!_etwRunning && Stopwatch.GetTimestamp() >= _nextEtwRetryTicks)
                    TryStartEtwLocked();

                if (_etwRunning)
                {
                    double etwFps = ComputeEtwFpsLocked(fgPid);
                    snap.Fps = etwFps;
                    snap.FpsSource = double.IsNaN(etwFps) ? "" : "DXGI ETW";
                    snap.FpsStatus = double.IsNaN(etwFps) ? "waiting for game" : "";
                    return;
                }

                snap.Fps = double.NaN;
                snap.FpsSource = "";
                snap.FpsStatus = _etwAccessDenied ? "RTSS or Admin/ETW req." : _etwStatus;
            }
        }

        private static uint GetForegroundPid()
        {
            try
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero) return 0;
                uint pid;
                GetWindowThreadProcessId(fg, out pid);
                return pid;
            }
            catch { return 0; }
        }

        private bool TryReadRtss(uint fgPid, out double fps)
        {
            fps = double.NaN;
            IntPtr hMap = IntPtr.Zero;
            IntPtr pBase = IntPtr.Zero;
            try
            {
                hMap = OpenFileMapping(FILE_MAP_READ, false, "RTSSSharedMemoryV2");
                if (hMap == IntPtr.Zero) return false;

                pBase = MapViewOfFile(hMap, FILE_MAP_READ, 0, 0, UIntPtr.Zero);
                if (pBase == IntPtr.Zero) return false;

                uint sig = unchecked((uint)Marshal.ReadInt32(pBase, 0));
                uint ver = unchecked((uint)Marshal.ReadInt32(pBase, 4));
                if (sig != RTSS_SIGNATURE || ver < 0x00020000) return false;

                uint appEntrySize = unchecked((uint)Marshal.ReadInt32(pBase, 8));
                uint appArrOffset = unchecked((uint)Marshal.ReadInt32(pBase, 12));
                uint appArrSize = unchecked((uint)Marshal.ReadInt32(pBase, 16));
                if (appEntrySize < 284 || appArrSize == 0 || appArrSize > 512 || appArrOffset < 36)
                    return false;

                uint nowMs = unchecked((uint)Environment.TickCount);
                double fgFps = double.NaN;
                double bestFps = double.NaN;
                uint bestAge = uint.MaxValue;

                for (uint i = 0; i < appArrSize; i++)
                {
                    int entryOff = unchecked((int)(appArrOffset + i * appEntrySize));
                    uint pid = unchecked((uint)Marshal.ReadInt32(pBase, entryOff));
                    if (pid == 0) continue;

                    uint time0 = unchecked((uint)Marshal.ReadInt32(pBase, entryOff + 268));
                    uint time1 = unchecked((uint)Marshal.ReadInt32(pBase, entryOff + 272));
                    uint frames = unchecked((uint)Marshal.ReadInt32(pBase, entryOff + 276));

                    uint age = unchecked(nowMs - time1);
                    if (age > 2500 || time1 <= time0 || frames == 0) continue;

                    double curFps = (frames * 1000.0) / (time1 - time0);
                    if (curFps <= 0 || curFps > 2000) continue;

                    if (pid == fgPid)
                    {
                        fgFps = curFps;
                        break;
                    }
                    if (age < bestAge)
                    {
                        bestAge = age;
                        bestFps = curFps;
                    }
                }

                if (!double.IsNaN(fgFps)) { fps = fgFps; return true; }
                if (!double.IsNaN(bestFps)) { fps = bestFps; return true; }
                return false;
            }
            catch { return false; }
            finally
            {
                if (pBase != IntPtr.Zero) UnmapViewOfFile(pBase);
                if (hMap != IntPtr.Zero) CloseHandle(hMap);
            }
        }

        private static IntPtr AllocTraceProperties(out uint totalSize)
        {
            uint structSize = (uint)Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES));
            uint nameBytes = (uint)((EtwSessionName.Length + 1) * 2);
            totalSize = structSize + nameBytes;
            IntPtr ptr = Marshal.AllocHGlobal((int)totalSize);
            byte[] zeros = new byte[totalSize];
            Marshal.Copy(zeros, 0, ptr, (int)totalSize);

            var props = new EVENT_TRACE_PROPERTIES();
            props.Wnode.BufferSize = totalSize;
            props.Wnode.Flags = WNODE_FLAG_TRACED_GUID;
            props.Wnode.ClientContext = 1; // QPC clock
            props.LogFileMode = EVENT_TRACE_REAL_TIME_MODE;
            props.BufferSize = 64; // KB
            props.MinimumBuffers = 2;
            props.MaximumBuffers = 8;
            props.FlushTimer = 1;
            props.LoggerNameOffset = structSize;
            Marshal.StructureToPtr(props, ptr, false);

            byte[] nameBuf = Encoding.Unicode.GetBytes(EtwSessionName + "\0");
            Marshal.Copy(nameBuf, 0, new IntPtr(ptr.ToInt64() + structSize), nameBuf.Length);
            return ptr;
        }

        private void TryStartEtwLocked()
        {
            if (_etwRunning || _disposed) return;

            uint propSize;
            IntPtr props = AllocTraceProperties(out propSize);
            try
            {
                // Clean up any stale session from an earlier crashed run.
                ControlTraceW(0, EtwSessionName, props, EVENT_TRACE_CONTROL_STOP);

                Marshal.FreeHGlobal(props);
                props = AllocTraceProperties(out propSize);

                ulong sessionHandle;
                int err = StartTraceW(out sessionHandle, EtwSessionName, props);
                if (err == ERROR_ALREADY_EXISTS)
                {
                    ControlTraceW(0, EtwSessionName, props, EVENT_TRACE_CONTROL_STOP);
                    Marshal.FreeHGlobal(props);
                    props = AllocTraceProperties(out propSize);
                    err = StartTraceW(out sessionHandle, EtwSessionName, props);
                }

                if (err == ERROR_ACCESS_DENIED)
                {
                    _etwAccessDenied = true;
                    _etwStatus = "needs Admin/ETW";
                    _nextEtwRetryTicks = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 30;
                    return;
                }

                if (err != ERROR_SUCCESS)
                {
                    _etwStatus = "ETW err " + err;
                    _nextEtwRetryTicks = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 30;
                    return;
                }

                _sessionHandle = sessionHandle;
                Guid dxgi = DxgiProviderGuid;
                Guid d3d9 = D3d9ProviderGuid;
                EnableTraceEx2(sessionHandle, ref dxgi, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 4, 0, 0, 0, IntPtr.Zero);
                EnableTraceEx2(sessionHandle, ref d3d9, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 4, 0, 0, 0, IntPtr.Zero);

                _etwCallback = OnEventRecord;
                var logfile = new EVENT_TRACE_LOGFILEW();
                IntPtr loggerNamePtr = Marshal.StringToHGlobalUni(EtwSessionName);
                try
                {
                    logfile.LoggerName = loggerNamePtr;
                    logfile.ProcessTraceMode = PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD;
                    logfile.EventRecordCallback = Marshal.GetFunctionPointerForDelegate(_etwCallback);
                    ulong traceHandle = OpenTraceW(ref logfile);
                    if (traceHandle == INVALID_TRACEHANDLE)
                    {
                        ControlTraceW(_sessionHandle, EtwSessionName, props, EVENT_TRACE_CONTROL_STOP);
                        _sessionHandle = 0;
                        _etwStatus = "OpenTrace failed";
                        _nextEtwRetryTicks = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 30;
                        return;
                    }
                    _traceHandle = traceHandle;
                }
                finally
                {
                    Marshal.FreeHGlobal(loggerNamePtr);
                }

                _etwRunning = true;
                _etwAccessDenied = false;
                _etwStatus = "";

                ulong handleForThread = _traceHandle;
                _etwThread = new Thread(() =>
                {
                    try { ProcessTrace(new ulong[] { handleForThread }, 1, IntPtr.Zero, IntPtr.Zero); }
                    catch { }
                });
                _etwThread.IsBackground = true;
                _etwThread.Name = "SysPulse-FPS-ETW";
                _etwThread.Start();
            }
            catch (Exception ex)
            {
                _etwStatus = "ETW unavailable";
                _nextEtwRetryTicks = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 30;
                Debug.WriteLine("ETW FPS error: " + ex.Message);
            }
            finally
            {
                Marshal.FreeHGlobal(props);
            }
        }

        private void StopEtwLocked()
        {
            if (!_etwRunning && _sessionHandle == 0 && _traceHandle == INVALID_TRACEHANDLE)
                return;

            _etwRunning = false;
            ulong th = _traceHandle;
            _traceHandle = INVALID_TRACEHANDLE;
            ulong sh = _sessionHandle;
            _sessionHandle = 0;

            if (th != INVALID_TRACEHANDLE)
            {
                try { CloseTrace(th); } catch { }
            }

            uint propSize;
            IntPtr props = AllocTraceProperties(out propSize);
            try
            {
                ControlTraceW(sh, EtwSessionName, props, EVENT_TRACE_CONTROL_STOP);
            }
            catch { }
            finally
            {
                Marshal.FreeHGlobal(props);
            }
        }

        private void OnEventRecord(IntPtr recordPtr)
        {
            if (recordPtr == IntPtr.Zero) return;

            // Read directly from EVENT_HEADER prefix (zero allocations per frame).
            ushort eventId = unchecked((ushort)Marshal.ReadInt16(recordPtr, 40));
            if (eventId != EVENT_ID_DXGI_PRESENT_START && eventId != EVENT_ID_D3D9_PRESENT_START)
                return;

            uint p0 = unchecked((uint)Marshal.ReadInt32(recordPtr, 24));
            bool isDxgi = (eventId == EVENT_ID_DXGI_PRESENT_START && p0 == 0xca11c036u);
            bool isD3d9 = (eventId == EVENT_ID_D3D9_PRESENT_START && p0 == 0x783aca0au);
            if (!isDxgi && !isD3d9) return;

            uint pid = unchecked((uint)Marshal.ReadInt32(recordPtr, 12));
            if (pid == 0 || pid == _ownPid) return;

            long now = Stopwatch.GetTimestamp();
            long cutoff = now - Stopwatch.Frequency;

            lock (_lock)
            {
                Queue<long> q;
                if (!_frameTicks.TryGetValue(pid, out q))
                {
                    q = new Queue<long>(128);
                    _frameTicks[pid] = q;
                }
                q.Enqueue(now);
                while (q.Count > 0 && q.Peek() < cutoff)
                    q.Dequeue();

                // Guard against unbounded memory if a game/app runs > 2000 FPS
                while (q.Count > 2048)
                    q.Dequeue();
            }
        }

        private bool IsIgnoredSystemPid(uint pid)
        {
            if (pid == 0 || pid == _ownPid) return true;
            if (_ignoredPids.Contains(pid)) return true;
            try
            {
                using (var p = Process.GetProcessById((int)pid))
                {
                    string n = (p.ProcessName ?? "").ToLowerInvariant();
                    if (n == "dwm" || n == "explorer" || n == "csrss" || n == "svchost" || n == "powershell")
                    {
                        _ignoredPids.Add(pid);
                        return true;
                    }
                }
            }
            catch { return true; }
            return false;
        }

        private double ComputeEtwFpsLocked(uint fgPid)
        {
            long now = Stopwatch.GetTimestamp();
            long cutoff = now - Stopwatch.Frequency;
            long staleCutoff = now - (long)(Stopwatch.Frequency * 1.5);

            // Periodically prune exited/idle processes.
            if (++_pruneCounter >= 10)
            {
                _pruneCounter = 0;
                var stale = new List<uint>();
                foreach (var kv in _frameTicks)
                {
                    while (kv.Value.Count > 0 && kv.Value.Peek() < staleCutoff)
                        kv.Value.Dequeue();
                    if (kv.Value.Count == 0) stale.Add(kv.Key);
                }
                foreach (uint k in stale) _frameTicks.Remove(k);
            }

            // Prefer the foreground window if it is actively presenting frames.
            if (fgPid != 0 && !IsIgnoredSystemPid(fgPid))
            {
                Queue<long> fgQ;
                if (_frameTicks.TryGetValue(fgPid, out fgQ))
                {
                    while (fgQ.Count > 0 && fgQ.Peek() < cutoff) fgQ.Dequeue();
                    if (fgQ.Count > 0)
                    {
                        _lastActiveGamePid = fgPid;
                        return fgQ.Count;
                    }
                }
            }

            // Fallback to the last active presenting game (e.g. multi-monitor focus on browser/chat).
            if (_lastActiveGamePid != 0)
            {
                Queue<long> q;
                if (_frameTicks.TryGetValue(_lastActiveGamePid, out q))
                {
                    while (q.Count > 0 && q.Peek() < cutoff) q.Dequeue();
                    if (q.Count > 0) return q.Count;
                }
                _lastActiveGamePid = 0;
            }

            // Otherwise pick the highest-rate non-system process currently presenting frames.
            uint bestPid = 0;
            int bestCount = 0;
            foreach (var kv in _frameTicks)
            {
                if (IsIgnoredSystemPid(kv.Key)) continue;
                while (kv.Value.Count > 0 && kv.Value.Peek() < cutoff) kv.Value.Dequeue();
                if (kv.Value.Count > bestCount)
                {
                    bestCount = kv.Value.Count;
                    bestPid = kv.Key;
                }
            }

            if (bestPid != 0 && bestCount > 0)
            {
                _lastActiveGamePid = bestPid;
                return bestCount;
            }
            return double.NaN;
        }

        public void Dispose()
        {
            lock (_lock)
            {
                _disposed = true;
                _enabled = false;
                StopEtwLocked();
                _frameTicks.Clear();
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

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hWnd);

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
        private TextBlock _cpuLbl, _gpuLbl, _ramLbl, _fpsLbl;
        private TextBlock _cpuVal, _gpuVal, _ramVal, _fpsVal;
        private TextBlock _cpuTempVal, _gpuTempVal;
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
        private TextBlock _ttGpuLine, _ttCpuLine, _ttRamLine, _ttFpsLine, _ttNetLine, _ttNicLine;

        public OverlayWindow(AppSettings settings)
        {
            _settings = settings;
            _monitor = new SystemMonitor();
            _monitor.SetFpsEnabled(_settings.ShowFps);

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
            _ttFpsLine = MakeTooltipLine(false);
            _ttNetLine = MakeTooltipLine(false);
            _ttNicLine = MakeTooltipLine(false);
            _ttNicLine.Opacity = 0.72;
            _ttNicLine.Margin = new Thickness(0, 2, 0, 0);

            sp.Children.Add(_ttCpuLine);
            sp.Children.Add(_ttGpuLine);
            sp.Children.Add(_ttRamLine);
            sp.Children.Add(_ttFpsLine);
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
                foreach (var tb in new[] { _ttCpuLine, _ttGpuLine, _ttRamLine, _ttFpsLine, _ttNetLine, _ttNicLine })
                    tb.Foreground = _valueBrush;
            }
        }

        private void BuildUI()
        {
            _cpuLbl = _gpuLbl = _ramLbl = _fpsLbl = null;
            _cpuVal = _gpuVal = _ramVal = _fpsVal = null;
            _cpuTempVal = _gpuTempVal = null;
            _upArrow = _downArrow = _upVal = _downVal = null;
            _cpuBarTrack = _gpuBarTrack = _ramBarTrack = null;
            _cpuBarFill = _gpuBarFill = _ramBarFill = null;
            _divider = null;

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

        private FrameworkElement CreateMetricCell(string label, bool showUsage, bool showTemp,
            out TextBlock lbl, out TextBlock usageVal, out TextBlock tempVal,
            out WpfRect track, out WpfRect fill, double valWidth, double tempWidth, bool compact)
        {
            usageVal = null;
            tempVal = null;
            track = null;
            fill = null;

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
            row.Children.Add(lbl);

            if (showUsage)
            {
                usageVal = new TextBlock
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
                row.Children.Add(usageVal);
            }

            if (showTemp)
            {
                tempVal = new TextBlock
                {
                    Text = "--°C",
                    FontFamily = MonoFont,
                    FontSize = compact ? 10.5 : 11.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = _valueBrush,
                    Width = tempWidth,
                    TextAlignment = TextAlignment.Right,
                    VerticalAlignment = MediaVerticalAlignment.Center,
                    Margin = showUsage ? new Thickness(compact ? 4 : 5, 0, 0, 0) : new Thickness(0)
                };
                row.Children.Add(tempVal);
            }

            outer.Children.Add(row);

            if (showUsage)
            {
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
            }

            return outer;
        }

        private List<FrameworkElement> BuildSystemCells(bool compact)
        {
            var cells = new List<FrameworkElement>();
            double valW = compact ? 29 : 32;
            double tempW = compact ? 37 : 42;

            if (_settings.ShowCpuUsage || _settings.ShowCpuTemp)
            {
                cells.Add(CreateMetricCell("CPU", _settings.ShowCpuUsage, _settings.ShowCpuTemp,
                    out _cpuLbl, out _cpuVal, out _cpuTempVal,
                    out _cpuBarTrack, out _cpuBarFill, valW, tempW, compact));
            }
            if (_settings.ShowGpuUsage || _settings.ShowGpuTemp)
            {
                cells.Add(CreateMetricCell("GPU", _settings.ShowGpuUsage, _settings.ShowGpuTemp,
                    out _gpuLbl, out _gpuVal, out _gpuTempVal,
                    out _gpuBarTrack, out _gpuBarFill, valW, tempW, compact));
            }
            if (_settings.ShowRamUsage)
            {
                TextBlock unusedTemp;
                cells.Add(CreateMetricCell("RAM", true, false,
                    out _ramLbl, out _ramVal, out unusedTemp,
                    out _ramBarTrack, out _ramBarFill, valW, tempW, compact));
            }
            if (_settings.ShowFps)
            {
                var fpsRow = new StackPanel
                {
                    Orientation = MediaOrientation.Horizontal,
                    VerticalAlignment = MediaVerticalAlignment.Center
                };
                _fpsLbl = new TextBlock
                {
                    Text = "FPS",
                    FontFamily = LabelFont,
                    FontSize = compact ? 9.5 : 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _labelBrush,
                    VerticalAlignment = MediaVerticalAlignment.Center,
                    Margin = new Thickness(0, 0, compact ? 3 : 4, 0)
                };
                _fpsVal = new TextBlock
                {
                    Text = " --",
                    FontFamily = MonoFont,
                    FontSize = compact ? 10.5 : 11.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = _valueBrush,
                    Width = compact ? 29 : 32,
                    TextAlignment = TextAlignment.Right,
                    VerticalAlignment = MediaVerticalAlignment.Center
                };
                fpsRow.Children.Add(_fpsLbl);
                fpsRow.Children.Add(_fpsVal);
                cells.Add(fpsRow);
            }

            for (int i = 0; i < cells.Count; i++)
            {
                if (i < cells.Count - 1)
                    cells[i].Margin = new Thickness(0, 0, 10, 0);
            }

            return cells;
        }

        private StackPanel BuildNetworkPanel(bool compact, double pairGap)
        {
            if (!_settings.ShowNetDown && !_settings.ShowNetUp) return null;

            var netRow = new StackPanel
            {
                Orientation = MediaOrientation.Horizontal,
                VerticalAlignment = MediaVerticalAlignment.Center,
                HorizontalAlignment = MediaHorizontalAlignment.Center
            };

            if (_settings.ShowNetDown)
            {
                _downArrow = new TextBlock
                {
                    Text = "↓",
                    FontFamily = LabelFont,
                    FontSize = compact ? 10 : 11,
                    FontWeight = FontWeights.Bold,
                    Foreground = _downBrush,
                    VerticalAlignment = MediaVerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 2, 0)
                };
                _downVal = new TextBlock
                {
                    Text = "0 KB/s",
                    FontFamily = MonoFont,
                    FontSize = compact ? 10 : 11,
                    Foreground = _valueBrush,
                    Width = compact ? 54 : 58,
                    TextAlignment = TextAlignment.Right,
                    VerticalAlignment = MediaVerticalAlignment.Center,
                    Margin = _settings.ShowNetUp ? new Thickness(0, 0, pairGap, 0) : new Thickness(0)
                };
                netRow.Children.Add(_downArrow);
                netRow.Children.Add(_downVal);
            }

            if (_settings.ShowNetUp)
            {
                _upArrow = new TextBlock
                {
                    Text = "↑",
                    FontFamily = LabelFont,
                    FontSize = compact ? 10 : 11,
                    FontWeight = FontWeights.Bold,
                    Foreground = _upBrush,
                    VerticalAlignment = MediaVerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 2, 0)
                };
                _upVal = new TextBlock
                {
                    Text = "0 KB/s",
                    FontFamily = MonoFont,
                    FontSize = compact ? 10 : 11,
                    Foreground = _valueBrush,
                    Width = compact ? 54 : 58,
                    TextAlignment = TextAlignment.Right,
                    VerticalAlignment = MediaVerticalAlignment.Center
                };
                netRow.Children.Add(_upArrow);
                netRow.Children.Add(_upVal);
            }

            return netRow;
        }

        private void BuildSingleLineLayout()
        {
            _contentHost.Orientation = MediaOrientation.Horizontal;

            var sysCells = BuildSystemCells(false);
            var netPanel = BuildNetworkPanel(false, 10);

            foreach (var cell in sysCells)
                _contentHost.Children.Add(cell);

            if (sysCells.Count > 0 && netPanel != null)
            {
                sysCells[sysCells.Count - 1].Margin = new Thickness(0, 0, 10, 0);
                _divider = new Border
                {
                    Width = 1,
                    Height = 16,
                    Background = _dividerBrush,
                    VerticalAlignment = MediaVerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0)
                };
                _contentHost.Children.Add(_divider);
            }

            if (netPanel != null)
                _contentHost.Children.Add(netPanel);
        }

        private void BuildTwoRowLayout()
        {
            _contentHost.Orientation = MediaOrientation.Vertical;

            var sysCells = BuildSystemCells(true);
            var netPanel = BuildNetworkPanel(true, 14);

            if (sysCells.Count > 0)
            {
                var topRow = new StackPanel
                {
                    Orientation = MediaOrientation.Horizontal,
                    HorizontalAlignment = MediaHorizontalAlignment.Center,
                    Margin = netPanel != null ? new Thickness(0, 0, 0, 3) : new Thickness(0)
                };
                foreach (var cell in sysCells)
                    topRow.Children.Add(cell);
                _contentHost.Children.Add(topRow);
            }

            if (netPanel != null)
                _contentHost.Children.Add(netPanel);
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
            if (_cpuVal != null)
            {
                _cpuVal.Text = string.Format("{0,3:0}%", s.CpuPercent);
                SetBar(_cpuBarTrack, _cpuBarFill, s.CpuPercent);
            }
            if (_cpuTempVal != null)
            {
                _cpuTempVal.Text = FormatTemp(s.CpuTempC, _settings.CpuTempUnit);
                _cpuTempVal.Foreground = GetTempBrush(s.CpuTempC);
            }
            if (_ramVal != null)
            {
                _ramVal.Text = string.Format("{0,3:0}%", s.RamPercent);
                SetBar(_ramBarTrack, _ramBarFill, s.RamPercent);
            }
            if (_fpsVal != null)
            {
                _fpsVal.Text = !double.IsNaN(s.Fps)
                    ? string.Format("{0,3:0}", Math.Round(s.Fps))
                    : " --";
            }
            if (_gpuVal != null)
            {
                _gpuVal.Text = s.GpuAvailable ? string.Format("{0,3:0}%", s.GpuPercent) : " --%";
                SetBar(_gpuBarTrack, _gpuBarFill, s.GpuAvailable ? s.GpuPercent : 0);
            }
            if (_gpuTempVal != null)
            {
                _gpuTempVal.Text = s.GpuAvailable
                    ? FormatTemp(s.GpuTempC, _settings.GpuTempUnit)
                    : FormatTemp(double.NaN, _settings.GpuTempUnit);
                _gpuTempVal.Foreground = s.GpuAvailable ? GetTempBrush(s.GpuTempC) : _valueBrush;
            }
            if (_downVal != null)
                _downVal.Text = FormatRate(s.NetDownBytesPerSec);
            if (_upVal != null)
                _upVal.Text = FormatRate(s.NetUpBytesPerSec);

            // Rich hover tooltip
            string cpuTempPart = !double.IsNaN(s.CpuTempC)
                ? "  " + FormatTemp(s.CpuTempC, _settings.CpuTempUnit)
                : "  N/A (no sensor)";
            _ttCpuLine.Text = string.Format("CPU   {0,5:0.0}%{1}", s.CpuPercent, cpuTempPart);

            if (s.GpuAvailable)
            {
                string tempPart = !double.IsNaN(s.GpuTempC)
                    ? "  " + FormatTemp(s.GpuTempC, _settings.GpuTempUnit)
                    : "";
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
            if (!double.IsNaN(s.Fps))
                _ttFpsLine.Text = string.Format("FPS   {0,5:0}    ({1})", Math.Round(s.Fps), s.FpsSource);
            else if (!_settings.ShowFps)
                _ttFpsLine.Text = "FPS     off    (enable in Show Metrics)";
            else
                _ttFpsLine.Text = string.Format("FPS      --    ({0})",
                    string.IsNullOrEmpty(s.FpsStatus) ? "waiting for game" : s.FpsStatus);
            _ttFpsLine.Visibility = _settings.ShowFps ? Visibility.Visible : Visibility.Collapsed;
            _ttNetLine.Text = string.Format("NET   ↓ {0}   ↑ {1}",
                FormatRate(s.NetDownBytesPerSec), FormatRate(s.NetUpBytesPerSec));

            string adapterText = string.IsNullOrEmpty(s.ActiveNicName)
                ? "Adapter: (detecting...)"
                : "Adapter: " + s.ActiveNicName;
            if (!string.IsNullOrEmpty(s.GpuName))
                adapterText += "  |  " + s.GpuName;
            if (!string.IsNullOrEmpty(s.CpuTempSource))
                adapterText += "  |  CPU: " + s.CpuTempSource;
            _ttNicLine.Text = adapterText;

            // Keep tray tooltip updated (WinForms limit is 63 chars)
            string trayTxt = string.Format("CPU {0:0}%{1} GPU {2}{3}\n↓{4} ↑{5}",
                s.CpuPercent,
                !double.IsNaN(s.CpuTempC) ? " " + FormatTemp(s.CpuTempC, _settings.CpuTempUnit) : "",
                s.GpuAvailable ? string.Format("{0:0}%", s.GpuPercent) : "--",
                (s.GpuAvailable && !double.IsNaN(s.GpuTempC)) ? " " + FormatTemp(s.GpuTempC, _settings.GpuTempUnit) : "",
                FormatRate(s.NetDownBytesPerSec),
                FormatRate(s.NetUpBytesPerSec));
            if (trayTxt.Length > 63) trayTxt = trayTxt.Substring(0, 63);
            if (_trayIcon != null) _trayIcon.Text = trayTxt;
        }

        private static double ConvertTemp(double tempC, TempUnitMode unit)
        {
            return unit == TempUnitMode.Fahrenheit ? (tempC * 9.0 / 5.0 + 32.0) : tempC;
        }

        private static string FormatTemp(double tempC, TempUnitMode unit)
        {
            string suffix = unit == TempUnitMode.Fahrenheit ? "°F" : "°C";
            if (double.IsNaN(tempC) || tempC < -50 || tempC > 200)
                return "--" + suffix;
            return string.Format("{0:0}{1}", Math.Round(ConvertTemp(tempC, unit)), suffix);
        }

        private SolidColorBrush GetTempBrush(double tempC)
        {
            if (double.IsNaN(tempC)) return _valueBrush;
            if (tempC >= 90) return _accentHigh;
            if (tempC >= 75) return _accentWarn;
            return _valueBrush;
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

        private WinForms.Screen ResolveTargetScreen()
        {
            string target = _settings.TargetScreen;
            if (string.IsNullOrEmpty(target) || string.Equals(target, "Primary", StringComparison.OrdinalIgnoreCase))
                return WinForms.Screen.PrimaryScreen;

            foreach (var scr in WinForms.Screen.AllScreens)
            {
                if (string.Equals(scr.DeviceName, target, StringComparison.OrdinalIgnoreCase))
                    return scr;
            }
            return WinForms.Screen.PrimaryScreen;
        }

        private IntPtr FindTaskbarForScreen(WinForms.Screen targetScreen)
        {
            if (targetScreen == null || targetScreen.Primary)
                return NativeMethods.FindWindow("Shell_TrayWnd", null);

            IntPtr found = IntPtr.Zero;
            NativeMethods.EnumWindows((hWnd, lp) =>
            {
                var cls = new StringBuilder(64);
                NativeMethods.GetClassName(hWnd, cls, cls.Capacity);
                if (cls.ToString() != "Shell_SecondaryTrayWnd") return true;

                try
                {
                    var scr = WinForms.Screen.FromHandle(hWnd);
                    if (scr != null && string.Equals(scr.DeviceName, targetScreen.DeviceName, StringComparison.OrdinalIgnoreCase))
                    {
                        found = hWnd;
                        return false;
                    }
                }
                catch { }
                return true;
            }, IntPtr.Zero);

            return found;
        }

        private double GetWindowDpiScale(IntPtr hwnd, double fallback)
        {
            if (hwnd == IntPtr.Zero) return fallback;
            try
            {
                uint dpi = NativeMethods.GetDpiForWindow(hwnd);
                if (dpi >= 72 && dpi <= 480) return dpi / 96.0;
            }
            catch { }
            return fallback;
        }

        private static string FormatScreenLabel(WinForms.Screen scr)
        {
            string size = string.Format("{0}×{1}", scr.Bounds.Width, scr.Bounds.Height);
            if (scr.Primary) return string.Format("Main Screen ({0})", size);

            string dev = scr.DeviceName ?? "Display";
            int idx = dev.LastIndexOf("DISPLAY", StringComparison.OrdinalIgnoreCase);
            string friendly = idx >= 0 ? "Display " + dev.Substring(idx + 7) : dev;
            return string.Format("{0} ({1})", friendly, size);
        }

        private void SwitchTargetScreen(string screenKey)
        {
            _settings.TargetScreen = string.IsNullOrEmpty(screenKey) ? "Primary" : screenKey;
            _settings.FloatX = double.NaN;
            _settings.FloatY = double.NaN;
            _settings.Save();

            if (_settings.Mode == DisplayMode.Taskbar)
                RepositionOnTaskbar();
            else
                RestoreFloatingPosition();
        }

        private bool IsFullscreenOnTargetScreen(WinForms.Screen targetScreen)
        {
            try
            {
                if (targetScreen == null) targetScreen = WinForms.Screen.PrimaryScreen;
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == _hwnd) return false;

                var cls = new StringBuilder(128);
                NativeMethods.GetClassName(fg, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" ||
                    c == "Progman" || c == "WorkerW")
                    return false;

                var fgScreen = WinForms.Screen.FromHandle(fg);
                if (fgScreen == null || !string.Equals(fgScreen.DeviceName, targetScreen.DeviceName, StringComparison.OrdinalIgnoreCase))
                    return false;

                int quns;
                if (NativeMethods.SHQueryUserNotificationState(out quns) == 0 &&
                    quns == NativeMethods.QUNS_RUNNING_D3D_FULL_SCREEN)
                    return true;

                NativeMethods.RECT r;
                if (!NativeMethods.GetWindowRect(fg, out r)) return false;

                var bounds = targetScreen.Bounds;
                return r.Left <= bounds.Left &&
                       r.Top <= bounds.Top &&
                       r.Right >= bounds.Right &&
                       r.Bottom >= bounds.Bottom;
            }
            catch { return false; }
        }

        private void MaintainPositionAndVisibility()
        {
            if (_hwnd == IntPtr.Zero) return;

            var targetScreen = ResolveTargetScreen();
            bool shouldHide = false;
            if (_settings.HideInFullscreen && IsFullscreenOnTargetScreen(targetScreen))
                shouldHide = true;

            if (_settings.Mode == DisplayMode.Taskbar)
            {
                IntPtr taskbar = FindTaskbarForScreen(targetScreen);
                if (taskbar != IntPtr.Zero)
                {
                    if (!NativeMethods.IsWindowVisible(taskbar))
                    {
                        shouldHide = true;
                    }
                    else
                    {
                        NativeMethods.RECT tbRect;
                        if (NativeMethods.GetWindowRect(taskbar, out tbRect))
                        {
                            var b = targetScreen.Bounds;
                            // Taskbar auto-hidden off-screen on any edge
                            if (tbRect.Top >= b.Bottom - 4 ||
                                tbRect.Bottom <= b.Top + 4 ||
                                tbRect.Left >= b.Right - 4 ||
                                tbRect.Right <= b.Left + 4)
                                shouldHide = true;
                        }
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

            var targetScreen = ResolveTargetScreen();
            IntPtr taskbar = FindTaskbarForScreen(targetScreen);

            double fallbackDpiX = GetDpiScaleX();
            double fallbackDpiY = GetDpiScaleY();
            double dpiX = GetWindowDpiScale(taskbar, fallbackDpiX);
            double dpiY = GetWindowDpiScale(taskbar, fallbackDpiY);

            double logicalW = ActualWidth > 1 ? ActualWidth : DesiredSize.Width;
            double logicalH = ActualHeight > 1 ? ActualHeight : DesiredSize.Height;
            int winW = Math.Max(1, (int)Math.Round(logicalW * dpiX));
            int winH = Math.Max(1, (int)Math.Round(logicalH * dpiY));
            if (winW <= 1 || winH <= 1) return;

            // If Windows has taskbars turned off on this secondary monitor, fall back to its bottom-right work area.
            if (taskbar == IntPtr.Zero)
            {
                var wa = targetScreen.WorkingArea;
                int offsetPxFb = (int)Math.Round(_settings.TaskbarOffsetX * fallbackDpiX);
                int fbX = wa.Right - offsetPxFb - winW;
                int fbY = wa.Bottom - winH - 6;
                fbX = Math.Max(wa.Left + 4, Math.Min(wa.Right - winW - 2, fbX));
                NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST,
                    fbX, fbY, 0, 0,
                    NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
                return;
            }

            NativeMethods.RECT tbRect;
            if (!NativeMethods.GetWindowRect(taskbar, out tbRect)) return;

            int anchorX;
            int maxRightX;
            if (targetScreen.Primary)
            {
                IntPtr notify = NativeMethods.FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
                NativeMethods.RECT notifyRect = new NativeMethods.RECT
                {
                    Left = tbRect.Right - (int)Math.Round(200 * dpiX),
                    Top = tbRect.Top,
                    Right = tbRect.Right,
                    Bottom = tbRect.Bottom
                };
                if (notify != IntPtr.Zero)
                    NativeMethods.GetWindowRect(notify, out notifyRect);

                anchorX = notifyRect.Left;
                maxRightX = notifyRect.Left - winW - 2;
            }
            else
            {
                // Windows 11 secondary taskbars render the clock via XAML (no TrayNotifyWnd).
                // Reserve space for the clock on the right edge; Shift+Drag fine-tunes freely.
                IntPtr notify = NativeMethods.FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
                if (notify != IntPtr.Zero)
                {
                    NativeMethods.RECT notifyRect;
                    if (NativeMethods.GetWindowRect(notify, out notifyRect))
                        anchorX = notifyRect.Left;
                    else
                        anchorX = tbRect.Right - (int)Math.Round(92 * dpiX);
                }
                else
                {
                    anchorX = tbRect.Right - (int)Math.Round(92 * dpiX);
                }
                maxRightX = tbRect.Right - winW - 2;
            }

            int tbHeight = tbRect.Bottom - tbRect.Top;
            int offsetPx = (int)Math.Round(_settings.TaskbarOffsetX * dpiX);
            int targetX = anchorX - offsetPx - winW;
            int targetY = tbRect.Top + (tbHeight - winH) / 2;

            // Clamp inside taskbar horizontal bounds
            targetX = Math.Max(tbRect.Left + 8, Math.Min(maxRightX, targetX));

            NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST,
                targetX, targetY, 0, 0,
                NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
        }

        private void RestoreFloatingPosition()
        {
            if (_hwnd == IntPtr.Zero) return;
            var targetScreen = ResolveTargetScreen();
            var wa = targetScreen.WorkingArea;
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
                x = wa.Right - winW - 24;
                y = wa.Bottom - winH - 18;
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
                x = wa.Right - winW - 24;
                y = wa.Bottom - winH - 18;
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
                        var curScr = WinForms.Screen.FromHandle(_hwnd);
                        if (curScr != null)
                            _settings.TargetScreen = curScr.Primary ? "Primary" : curScr.DeviceName;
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

            // Screen submenu (multi-monitor support; Main Screen is default)
            var screenMenu = new WinForms.ToolStripMenuItem("Screen");
            var activeScreen = ResolveTargetScreen();
            var screens = new List<WinForms.Screen>(WinForms.Screen.AllScreens);
            screens.Sort((a, b) =>
            {
                if (a.Primary != b.Primary) return a.Primary ? -1 : 1;
                int cmp = a.Bounds.X.CompareTo(b.Bounds.X);
                return cmp != 0 ? cmp : a.Bounds.Y.CompareTo(b.Bounds.Y);
            });
            foreach (var scr in screens)
            {
                string key = scr.Primary ? "Primary" : scr.DeviceName;
                bool isSelected = string.Equals(scr.DeviceName, activeScreen.DeviceName, StringComparison.OrdinalIgnoreCase);
                var item = new WinForms.ToolStripMenuItem(FormatScreenLabel(scr)) { Checked = isSelected };
                item.Click += (s, e) => SwitchTargetScreen(key);
                screenMenu.DropDownItems.Add(item);
            }
            menu.Items.Add(screenMenu);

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

            // Show Metrics submenu (keep open while toggling multiple items)
            var metricsMenu = new WinForms.ToolStripMenuItem("Show Metrics");
            var metricItems = new List<Tuple<WinForms.ToolStripMenuItem, Func<bool>>>();
            Action syncMetricItems = () =>
            {
                int count = _settings.VisibleMetricCount;
                foreach (var pair in metricItems)
                {
                    bool isChecked = pair.Item2();
                    pair.Item1.Checked = isChecked;
                    // Prevent hiding the last remaining metric
                    pair.Item1.Enabled = !isChecked || count > 1;
                }
            };
            Func<string, Func<bool>, Action<bool>, bool, WinForms.ToolStripMenuItem> makeMetricItem =
                (text, getter, setter, refreshCpuTemp) =>
                {
                    var item = new WinForms.ToolStripMenuItem(text) { Checked = getter() };
                    item.Click += (s, e) =>
                    {
                        bool next = !getter();
                        if (!next && _settings.VisibleMetricCount <= 1) return;
                        setter(next);
                        _settings.Save();
                        if (refreshCpuTemp && next)
                            _monitor.RequestCpuTempRefreshNow();
                        _monitor.SetFpsEnabled(_settings.ShowFps);
                        UpdateMetrics();
                        RebuildVisuals();
                        syncMetricItems();
                    };
                    metricItems.Add(Tuple.Create(item, getter));
                    return item;
                };

            metricsMenu.DropDownItems.Add(makeMetricItem("CPU Usage", () => _settings.ShowCpuUsage, v => _settings.ShowCpuUsage = v, false));
            metricsMenu.DropDownItems.Add(makeMetricItem("CPU Temperature", () => _settings.ShowCpuTemp, v => _settings.ShowCpuTemp = v, true));
            metricsMenu.DropDownItems.Add(makeMetricItem("GPU Usage", () => _settings.ShowGpuUsage, v => _settings.ShowGpuUsage = v, false));
            metricsMenu.DropDownItems.Add(makeMetricItem("GPU Temperature", () => _settings.ShowGpuTemp, v => _settings.ShowGpuTemp = v, false));
            metricsMenu.DropDownItems.Add(makeMetricItem("RAM Usage", () => _settings.ShowRamUsage, v => _settings.ShowRamUsage = v, false));
            metricsMenu.DropDownItems.Add(makeMetricItem("Game FPS", () => _settings.ShowFps, v => _settings.ShowFps = v, false));
            metricsMenu.DropDownItems.Add(new WinForms.ToolStripSeparator());
            metricsMenu.DropDownItems.Add(makeMetricItem("Download Speed", () => _settings.ShowNetDown, v => _settings.ShowNetDown = v, false));
            metricsMenu.DropDownItems.Add(makeMetricItem("Upload Speed", () => _settings.ShowNetUp, v => _settings.ShowNetUp = v, false));
            metricsMenu.DropDownItems.Add(new WinForms.ToolStripSeparator());
            var showAllItem = new WinForms.ToolStripMenuItem("Show All");
            showAllItem.Click += (s, e) =>
            {
                _settings.ShowCpuUsage = true;
                _settings.ShowCpuTemp = true;
                _settings.ShowGpuUsage = true;
                _settings.ShowGpuTemp = true;
                _settings.ShowRamUsage = true;
                _settings.ShowFps = true;
                _settings.ShowNetDown = true;
                _settings.ShowNetUp = true;
                _settings.Save();
                _monitor.RequestCpuTempRefreshNow();
                _monitor.SetFpsEnabled(true);
                UpdateMetrics();
                RebuildVisuals();
                syncMetricItems();
            };
            metricsMenu.DropDownItems.Add(showAllItem);
            metricsMenu.DropDown.Closing += (s, e) =>
            {
                if (e.CloseReason == WinForms.ToolStripDropDownCloseReason.ItemClicked)
                    e.Cancel = true;
            };
            syncMetricItems();
            menu.Items.Add(metricsMenu);

            // Network unit submenu
            var netMenu = new WinForms.ToolStripMenuItem("Network Units");
            var uBytes = new WinForms.ToolStripMenuItem("Bytes (KB/s, MB/s)") { Checked = _settings.NetUnit == NetUnitMode.Bytes };
            uBytes.Click += (s, e) => { _settings.NetUnit = NetUnitMode.Bytes; _settings.Save(); ApplyMetricsToUI(_lastSnap); };
            var uBits = new WinForms.ToolStripMenuItem("Bits (Kbps, Mbps)") { Checked = _settings.NetUnit == NetUnitMode.Bits };
            uBits.Click += (s, e) => { _settings.NetUnit = NetUnitMode.Bits; _settings.Save(); ApplyMetricsToUI(_lastSnap); };
            netMenu.DropDownItems.Add(uBytes);
            netMenu.DropDownItems.Add(uBits);
            menu.Items.Add(netMenu);

            // Temperature units submenu (independent per sensor)
            var tempMenu = new WinForms.ToolStripMenuItem("Temperature Units");
            var cpuTempMenu = new WinForms.ToolStripMenuItem("CPU Temperature");
            var cpuC = new WinForms.ToolStripMenuItem("Celsius (°C)") { Checked = _settings.CpuTempUnit == TempUnitMode.Celsius };
            cpuC.Click += (s, e) => { _settings.CpuTempUnit = TempUnitMode.Celsius; _settings.Save(); ApplyMetricsToUI(_lastSnap); };
            var cpuF = new WinForms.ToolStripMenuItem("Fahrenheit (°F)") { Checked = _settings.CpuTempUnit == TempUnitMode.Fahrenheit };
            cpuF.Click += (s, e) => { _settings.CpuTempUnit = TempUnitMode.Fahrenheit; _settings.Save(); ApplyMetricsToUI(_lastSnap); };
            cpuTempMenu.DropDownItems.Add(cpuC);
            cpuTempMenu.DropDownItems.Add(cpuF);

            var gpuTempMenu = new WinForms.ToolStripMenuItem("GPU Temperature");
            var gpuC = new WinForms.ToolStripMenuItem("Celsius (°C)") { Checked = _settings.GpuTempUnit == TempUnitMode.Celsius };
            gpuC.Click += (s, e) => { _settings.GpuTempUnit = TempUnitMode.Celsius; _settings.Save(); ApplyMetricsToUI(_lastSnap); };
            var gpuF = new WinForms.ToolStripMenuItem("Fahrenheit (°F)") { Checked = _settings.GpuTempUnit == TempUnitMode.Fahrenheit };
            gpuF.Click += (s, e) => { _settings.GpuTempUnit = TempUnitMode.Fahrenheit; _settings.Save(); ApplyMetricsToUI(_lastSnap); };
            gpuTempMenu.DropDownItems.Add(gpuC);
            gpuTempMenu.DropDownItems.Add(gpuF);

            tempMenu.DropDownItems.Add(cpuTempMenu);
            tempMenu.DropDownItems.Add(gpuTempMenu);
            menu.Items.Add(tempMenu);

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
