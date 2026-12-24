using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BugBox.Core;

public sealed class ProcessSampler
{
    private readonly Dictionary<int, TimeSpan> _lastCpu = new();
    private DateTimeOffset _lastAt = DateTimeOffset.MinValue;
    private HashSet<int> _lastPids = new();
    private readonly Dictionary<int, string> _lastNames = new();

    public TimelineSample Sample(out List<ProcessChange> changes)
    {
        changes = new List<ProcessChange>();
        var now = DateTimeOffset.UtcNow;
        var elapsedMs = _lastAt == DateTimeOffset.MinValue
            ? 0
            : Math.Max(1, (now - _lastAt).TotalMilliseconds);

        var metrics = new List<ProcessMetric>();
        var currentPids = new HashSet<int>();
        var currentNames = new Dictionary<int, string>();
        var nextCpu = new Dictionary<int, TimeSpan>();

        foreach (var process in Process.GetProcesses())
        {
            try
            {
                var pid = process.Id;
                var name = SafeName(process);
                currentPids.Add(pid);
                currentNames[pid] = name;

                TimeSpan cpuTime;
                try { cpuTime = process.TotalProcessorTime; }
                catch { cpuTime = TimeSpan.Zero; }

                nextCpu[pid] = cpuTime;
                double cpuPercent = 0;
                if (elapsedMs > 0 && _lastCpu.TryGetValue(pid, out var previous))
                {
                    var deltaMs = (cpuTime - previous).TotalMilliseconds;
                    if (deltaMs < 0) deltaMs = 0;
                    cpuPercent = deltaMs / elapsedMs / Math.Max(1, Environment.ProcessorCount) * 100.0;
                }

                long workingSet = 0;
                try { workingSet = process.WorkingSet64; }
                catch { /* access denied */ }

                string? path = null;
                try { path = process.MainModule?.FileName; }
                catch { /* access denied or exited */ }

                metrics.Add(new ProcessMetric
                {
                    Pid = pid,
                    Name = name,
                    CpuPercent = Math.Round(cpuPercent, 2),
                    WorkingSetBytes = workingSet,
                    Path = path
                });
            }
            catch
            {
                // Process exited while sampling.
            }
            finally
            {
                process.Dispose();
            }
        }

        if (_lastPids.Count > 0)
        {
            foreach (var pid in currentPids)
            {
                if (!_lastPids.Contains(pid))
                {
                    changes.Add(new ProcessChange
                    {
                        At = now,
                        Kind = "started",
                        Pid = pid,
                        Name = currentNames[pid]
                    });
                }
            }

            foreach (var pid in _lastPids)
            {
                if (!currentPids.Contains(pid))
                {
                    changes.Add(new ProcessChange
                    {
                        At = now,
                        Kind = "exited",
                        Pid = pid,
                        Name = _lastNames.GetValueOrDefault(pid, "?")
                    });
                }
            }
        }

        _lastCpu.Clear();
        foreach (var kv in nextCpu)
            _lastCpu[kv.Key] = kv.Value;
        _lastPids = currentPids;
        _lastNames.Clear();
        foreach (var kv in currentNames)
            _lastNames[kv.Key] = kv.Value;
        _lastAt = now;

        var top = metrics
            .OrderByDescending(p => p.CpuPercent)
            .ThenByDescending(p => p.WorkingSetBytes)
            .Take(30)
            .ToList();

        GetMemory(out var used, out var total);
        var cpu = Math.Min(100, Math.Round(metrics.Sum(p => p.CpuPercent), 2));

        return new TimelineSample
        {
            At = now,
            CpuPercent = cpu,
            MemoryUsedBytes = used,
            MemoryTotalBytes = total,
            ProcessCount = metrics.Count,
            TopProcess = top.FirstOrDefault()?.Name,
            Processes = top
        };
    }

    private static string SafeName(Process process)
    {
        try { return string.IsNullOrWhiteSpace(process.ProcessName) ? "?" : process.ProcessName; }
        catch { return "?"; }
    }

    private static void GetMemory(out long used, out long total)
    {
        used = 0;
        total = 0;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var status = new MEMORYSTATUSEX();
                status.dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>();
                if (GlobalMemoryStatusEx(ref status))
                {
                    total = (long)status.ullTotalPhys;
                    used = total - (long)status.ullAvailPhys;
                    return;
                }
            }

            var info = GC.GetGCMemoryInfo();
            total = info.TotalAvailableMemoryBytes;
            used = Process.GetCurrentProcess().WorkingSet64;
            if (File.Exists("/proc/meminfo"))
            {
                long memTotalKb = 0, memAvailKb = 0;
                foreach (var line in File.ReadLines("/proc/meminfo"))
                {
                    if (line.StartsWith("MemTotal:", StringComparison.Ordinal))
                        memTotalKb = ParseKb(line);
                    else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal))
                        memAvailKb = ParseKb(line);
                }
                if (memTotalKb > 0)
                {
                    total = memTotalKb * 1024;
                    used = Math.Max(0, total - memAvailKb * 1024);
                }
            }
        }
        catch
        {
            // Leave zeros if the OS query fails.
        }
    }

    private static long ParseKb(string line)
    {
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && long.TryParse(parts[1], out var kb) ? kb : 0;
    }

    [StructLayout(LayoutKind.Sequential)]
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

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
}
