using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using FanTemp.src.Core;
using LibreHardwareMonitor.Hardware.Cpu;

namespace FanTemp.src.SystemServices
{
    /// <summary>
    /// Windows 性能计数器统一管理器
    /// <para>按需读取原生系统指标和 Windows 性能计数器。</para>
    /// </summary>
    public class PerformanceCounterManager : IDisposable
    {
        // --- 核心计数器实例 ---
        private volatile WindowsCpuCounters? _cpu;
        private Task _initialization = Task.CompletedTask;
        private PdhQuery? _cpuLoad, _cpuFrequency, _disk, _smb;
        private (long? Read, long? Write, long At) _previousDisk;
        private bool _diskCollected;

        /// <summary>
        /// 标记计数器是否已完成初始化和预热。
        /// </summary>
        private volatile bool _initialized;
        public bool IsInitialized => _initialized;
        private volatile bool _cpuReady;
        internal bool CpuReady => _cpuReady;

        // Called under the hardware lock after Open. Reuse LHM's CPUID snapshot
        // and publish both native baselines independently of named counter setup.
        internal void UseCpu(GenericCpu? processor)
        {
            if (_cpuReady) return;
            WindowsCpuCounters? cpu = null;
            try
            {
                cpu = new WindowsCpuCounters(processor is { CpuId: [[var id, ..], ..] } ? id : null);
                cpu.ReadLoad(null);
                cpu.ReadClock();
                _cpu = cpu;
            }
            catch (Exception ex)
            {
                // Optional CPU counters must not prevent the fan devices from opening.
                cpu?.Dispose();
                Debug.WriteLine($"[CPU counters] {ex.Message}");
            }
            _cpuReady = true;
        }

        // Warm only requested groups. The sampling worker also opens groups
        // when settings change after startup.
        internal void InitializeAsync(Settings cfg)
        {
            bool Need(string key) => cfg.WebServerEnabled || cfg.IsAnyEnabled(key);
            bool load = cfg.PreferSystemCounters && Need("CPU.Load");
            bool frequency = cfg.PreferSystemCounters && Need("CPU.Clock");
            bool disk = string.IsNullOrEmpty(cfg.PreferredDisk) &&
                        (Need("DISK.Read") || Need("DISK.Write") || Need("DISK.Activity"));
            bool preferCounters = cfg.PreferSystemCounters;
            bool network = Need("NET") || Need("DATA");
            _initialization = Task.Run(() =>
            {
                if (load) ReadProcessorTime();
                if (frequency) ReadFrequency();
                if (disk) SampleDisk(preferCounters);
                if (network) Smb.Collect();
                _initialized = true;
            });
        }

        private float? ReadProcessorTime()
        {
            if (_cpuLoad == null)
            {
                _cpuLoad = new PdhQuery(@"\Processor Information(_Total)\% Processor Time");
                if (_cpuLoad[0] == 0)
                {
                    _cpuLoad.Dispose();
                    _cpuLoad = new PdhQuery(@"\Processor(_Total)\% Processor Time");
                }
            }
            return _cpuLoad.Collect() && _cpuLoad.Value(0) is float load and <= 100 ? load : null;
        }

        private float? ReadFrequency()
        {
            _cpuFrequency ??= new PdhQuery(@"\Processor Information(_Total)\Actual Frequency");
            return _cpuFrequency.Collect() ? ComponentProcessor.ValidClock(_cpuFrequency.Value(0)) : null;
        }

        public float? GetCpuLoad()
        {
            float? timed = IsInitialized ? ReadProcessorTime() : null;
            return _cpu?.ReadLoad(timed) ?? timed;
        }

        internal IReadOnlyList<string> CpuClockOptions => _cpu?.ClockOptions ?? [];

        internal bool IsCpuClockSourceUnsupported(string? source) =>
            CpuReady && !string.IsNullOrEmpty(source) && !CpuClockOptions.Contains(source);

        public float? GetCpuFreq() => GetCpuFreq(null);

        public float? GetCpuFreq(string? source)
        {
            return _cpu?.ReadClock(source) ?? (IsInitialized && string.IsNullOrEmpty(source)
                ? ReadFrequency() : null);
        }

        internal static (float? Percent, float TotalGB) PhysicalMemory(ulong total, ulong available)
        {
            if (total == 0 || available > total) return (null, 0);
            return ((float)((total - available) * 100d / total), total / 1073741824f);
        }

        internal static (float? Percent, float TotalGB) GetMemoryData()
        {
            var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            return GlobalMemoryStatusEx(ref status) ? PhysicalMemory(status.ullTotalPhys, status.ullAvailPhys) : default;
        }

        internal (float? Read, float? Write) GetDiskRates(bool preferSystemCounters) =>
            IsInitialized || _initialization.IsCompleted ? SampleDisk(preferSystemCounters) : default;

        private (float? Read, float? Write) SampleDisk(bool preferSystemCounters)
        {
            // Both paths read cumulative bytes for the same PhysicalDisk(_Total) instance.
            // A category snapshot does not open the drives or query SMART.
            long? read = null, write = null;
            _diskCollected = false;
            if (preferSystemCounters)
            {
                _disk ??= new PdhQuery(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec",
                    @"\PhysicalDisk(_Total)\Disk Write Bytes/sec", @"\PhysicalDisk(_Total)\% Disk Time");
                _diskCollected = _disk.Collect();
                if (_diskCollected) (read, write) = (_disk.RawBytes(0), _disk.RawBytes(1));
            }
            if (!read.HasValue || !write.HasValue)
            {
                var totals = DiskManager.ReadCounters("_Total");
                read ??= totals.Read;
                write ??= totals.Write;
            }
            return DiskRates(read, write, SystemClock.GetTickCount64());
        }

        internal (float? Read, float? Write) DiskRates(long? read, long? write, long now)
        {
            var last = _previousDisk;
            _previousDisk = (read, write, now);
            long elapsed = now - last.At;
            return (DiskManager.Rate(last.Read, read, elapsed), DiskManager.Rate(last.Write, write, elapsed));
        }

        public float? GetDiskActive() => _diskCollected ? _disk?.Value(2) : null;

        private PdhQuery Smb => _smb ??= new PdhQuery(
            @"\SMB Client Shares(_Total)\Write Bytes/sec", @"\SMB Server Shares(_Total)\Sent Bytes/sec",
            @"\SMB Client Shares(_Total)\Read Bytes/sec", @"\SMB Server Shares(_Total)\Received Bytes/sec");

        // Establish a baseline even when exclusion is switched on later.
        // Only active network monitoring needs an SMB query.
        internal void PrimeSmb()
        {
            if (IsInitialized && _smb == null) Smb.Collect();
        }

        public (long UpBytes, long DownBytes) GetEstimatedSmbBytes(double seconds)
        {
            if (!IsInitialized || !Smb.Collect()) return default;
            // Upload = client writes + server sends. Download = client reads + server receives.
            float up = (Smb.Value(0) ?? 0) + (Smb.Value(1) ?? 0);
            float down = (Smb.Value(2) ?? 0) + (Smb.Value(3) ?? 0);
            return ((long)(up * seconds), (long)(down * seconds));
        }

        public void Dispose()
        {
            if (_initialization.IsCompleted) DisposeCounters();
            else _ = _initialization.ContinueWith(_ => DisposeCounters(), TaskScheduler.Default);
        }

        private void DisposeCounters()
        {
            // 释放所有计数器资源
            _cpu?.Dispose();
            _cpuLoad?.Dispose();
            _cpuFrequency?.Dispose();
            _disk?.Dispose();
            _smb?.Dispose();
        }

        // --- Win32 API 内存结构体定义 ---
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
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
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
    }
}
