using System;
using System.IO;
using System.Runtime.InteropServices;
using DojinKuroko.Core.Models;

namespace DojinKuroko.Core.Diagnostics
{
    public static class EnvironmentDoctor
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MemoryStatusEx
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
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

        public static DoctorReport Inspect(string workDir)
        {
            var report = new DoctorReport
            {
                Os = RuntimeInformation.OSDescription.Trim(),
                CpuCores = Environment.ProcessorCount,
            };

            ReadMemoryInfo(report);
            ReadDiskInfo(workDir, report);

            // Recommend profile based on observed free RAM (conservative thresholds for no-swap VMs)
            if (report.AvailableRamMb < 1024)
            {
                report.RecommendedProfile = "vm-micro";
                report.Warnings.Add($"Low available RAM ({report.AvailableRamMb} MiB). Avoid local inference servers to prevent OOM kills; use 'profiles/vm-micro.yaml'.");
            }
            else if (report.AvailableRamMb < 5120)
            {
                report.RecommendedProfile = "vm-compact";
                report.Warnings.Add($"Moderate available RAM ({report.AvailableRamMb} MiB). Use '--sequential' one-shot mode ('profiles/vm-compact.yaml').");
            }
            else
            {
                report.RecommendedProfile = "vm-standard-cpu";
            }

            if (report.SwapTotalMb == 0 && RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                report.Warnings.Add("No swap detected. Always respect memory_budget_mb and avoid running multiple resident AI servers simultaneously.");
            }

            if (report.WorkDirIsTmpfs)
            {
                report.Warnings.Add($"Working directory '{workDir}' appears to be on tmpfs! Set KUROKO_CACHE_DIR to persistent storage so models/assets do not exhaust RAM.");
            }

            return report;
        }

        private static void ReadMemoryInfo(DoctorReport report)
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && File.Exists("/proc/meminfo"))
            {
                long totalKb = 0, availKb = 0, swapKb = 0;
                foreach (var line in File.ReadLines("/proc/meminfo"))
                {
                    if (line.StartsWith("MemTotal:", StringComparison.Ordinal))
                        totalKb = ParseProcKb(line);
                    else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal))
                        availKb = ParseProcKb(line);
                    else if (line.StartsWith("SwapTotal:", StringComparison.Ordinal))
                        swapKb = ParseProcKb(line);
                }

                report.TotalRamMb = totalKb / 1024;
                report.AvailableRamMb = availKb / 1024;
                report.SwapTotalMb = swapKb / 1024;
                return;
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var mem = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
                if (GlobalMemoryStatusEx(ref mem))
                {
                    report.TotalRamMb = (long)(mem.ullTotalPhys / (1024 * 1024));
                    report.AvailableRamMb = (long)(mem.ullAvailPhys / (1024 * 1024));
                    var swapBytes = mem.ullTotalPageFile > mem.ullTotalPhys ? mem.ullTotalPageFile - mem.ullTotalPhys : 0;
                    report.SwapTotalMb = (long)(swapBytes / (1024 * 1024));
                }
            }
        }

        private static long ParseProcKb(string line)
        {
            var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 && long.TryParse(parts[1], out var val) ? val : 0;
        }

        private static void ReadDiskInfo(string workDir, DoctorReport report)
        {
            try
            {
                var full = Path.GetFullPath(workDir);
                var root = Path.GetPathRoot(full);
                if (!string.IsNullOrEmpty(root))
                {
                    var drive = new DriveInfo(root);
                    if (drive.IsReady)
                        report.WorkDirFreeMb = drive.AvailableFreeSpace / (1024 * 1024);
                }

                if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && File.Exists("/proc/mounts"))
                {
                    string bestMount = "";
                    string bestFs = "";
                    foreach (var line in File.ReadLines("/proc/mounts"))
                    {
                        var parts = line.Split(' ');
                        if (parts.Length < 3) continue;
                        var mountPoint = parts[1];
                        var fsType = parts[2];
                        if (full.StartsWith(mountPoint, StringComparison.Ordinal) && mountPoint.Length >= bestMount.Length)
                        {
                            bestMount = mountPoint;
                            bestFs = fsType;
                        }
                    }
                    report.WorkDirIsTmpfs = string.Equals(bestFs, "tmpfs", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch
            {
                // Ignore inaccessible drive metadata in restricted sandboxes.
            }
        }
    }
}
