using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NetAi.LlmCore.Hardware;

/// <summary>
///     Hardware of this PC. CPU, graphics cards (vendor from the PCI id, memory from nvidia-smi, the registry or WMI), GPU
///     runtimes and physical disks are slow to read (WMI takes seconds on some PCs): read once in the background when the
///     service is created. Free RAM and drive space are read again after <see cref="CacheDuration" />, without WMI,
///     because pages call <see cref="GetInfo" /> while rendering. All queries are fault tolerant: what cannot be read is
///     reported as missing or 0.
/// </summary>
public sealed class HardwareInfoService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);
    private const int NvidiaSmiTimeoutMs = 3000;

    private const string DisplayClassKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    private readonly Lazy<GpuRuntimes> _runtimes = new(DetectRuntimes, LazyThreadSafetyMode.ExecutionAndPublication);
    private readonly Lazy<HardwareInfo> _static;
    private HardwareInfo? _cached;
    private long _cachedAt;

    public HardwareInfoService()
    {
        _static = new Lazy<HardwareInfo>(ReadStatic, LazyThreadSafetyMode.ExecutionAndPublication);
        _ = Task.Run(() => _static.Value);
    }

    /// <summary>Only the GPU runtimes (fast, no WMI).</summary>
    public GpuRuntimes GetRuntimes()
    {
        return _runtimes.Value;
    }

    public HardwareInfo GetInfo(bool forceRefresh = false)
    {
        var cached = Volatile.Read(ref _cached);
        if (!forceRefresh && cached is not null &&
            Environment.TickCount64 - Interlocked.Read(ref _cachedAt) < CacheDuration.TotalMilliseconds)
        {
            return cached;
        }

        var (totalRam, availableRam) = ReadMemory();
        var info = _static.Value;
        cached = new HardwareInfo
        {
            CpuName = info.CpuName,
            CpuArchitecture = info.CpuArchitecture,
            LogicalProcessors = info.LogicalProcessors,
            PhysicalCores = info.PhysicalCores,
            Gpus = info.Gpus,
            Runtimes = info.Runtimes,
            PhysicalDisks = info.PhysicalDisks,
            TotalRamBytes = totalRam > 0 ? totalRam : info.TotalRamBytes,
            AvailableRamBytes = totalRam > 0 ? availableRam : info.AvailableRamBytes,
            FixedDisks = ReadFixedDisks()
        };
        Volatile.Write(ref _cached, cached);
        Interlocked.Exchange(ref _cachedAt, Environment.TickCount64);
        return cached;
    }

    // ============================================================
    // Memory
    // ============================================================
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    /// <summary>Total and free physical memory without WMI; (0, 0) when Windows does not answer.</summary>
    private static (long Total, long Available) ReadMemory()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status) ? ((long)status.TotalPhys, (long)status.AvailPhys) : (0, 0);
    }

    // ============================================================
    // Read once
    // ============================================================
    private HardwareInfo ReadStatic()
    {
        var cpuName = "Unknown";
        var logical = Environment.ProcessorCount;
        var physical = 0;

        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor");
            using var results = searcher.Get();
            var first = true;
            var logicalSum = 0;
            foreach (var mo in results)
            {
                using (mo)
                {
                    if (first)
                    {
                        cpuName = mo["Name"]?.ToString()?.Trim() ?? cpuName;
                        first = false;
                    }

                    physical += Convert.ToInt32(mo["NumberOfCores"] ?? 0, CultureInfo.InvariantCulture);
                    logicalSum += Convert.ToInt32(mo["NumberOfLogicalProcessors"] ?? 0, CultureInfo.InvariantCulture);
                }
            }

            if (logicalSum > 0)
            {
                logical = logicalSum;
            }
        }
        catch
        {
            // WMI not available: the defaults stay
        }

        var (totalRam, availableRam) = ReadMemory();

        return new HardwareInfo
        {
            CpuName = cpuName,
            CpuArchitecture = RuntimeInformation.OSArchitecture,
            LogicalProcessors = logical,
            PhysicalCores = Math.Clamp(physical > 0 ? physical : logical, 1, Math.Max(1, logical)),
            TotalRamBytes = totalRam,
            AvailableRamBytes = availableRam,
            Gpus = ReadGpus(),
            Runtimes = _runtimes.Value,
            FixedDisks = ReadFixedDisks(),
            PhysicalDisks = ReadPhysicalDisks()
        };
    }

    // ============================================================
    // GPU runtimes
    // ============================================================
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CuDriverGetVersion(out int driverVersion);

    private static GpuRuntimes DetectRuntimes()
    {
        Version? cudaVersion = null;
        var hasCuda = false;

        try
        {
            if (NativeLibrary.TryLoad("nvcuda.dll", out var cuda))
            {
                hasCuda = true;
                try
                {
                    // cuDriverGetVersion needs no cuInit and returns the highest CUDA version the driver supports
                    if (NativeLibrary.TryGetExport(cuda, "cuDriverGetVersion", out var fn))
                    {
                        var getVersion = Marshal.GetDelegateForFunctionPointer<CuDriverGetVersion>(fn);
                        if (getVersion(out var raw) == 0)
                        {
                            cudaVersion = HardwareParsers.DecodeCudaDriverVersion(raw);
                        }
                    }
                }
                catch
                {
                    // Version unknown, driver present
                }
                finally
                {
                    NativeLibrary.Free(cuda);
                }
            }
        }
        catch
        {
            // ignore
        }

        var hasVulkan = false;
        try
        {
            if (NativeLibrary.TryLoad("vulkan-1.dll", out var vulkan))
            {
                hasVulkan = true;
                NativeLibrary.Free(vulkan);
            }
        }
        catch
        {
            // ignore
        }

        return new GpuRuntimes(hasCuda, cudaVersion, hasVulkan);
    }

    // ============================================================
    // GPUs
    // ============================================================

    /// <summary>
    ///     GPU list from WMI. Memory sources, best first: nvidia-smi (NVIDIA only), registry
    ///     <c>HardwareInformation.qwMemorySize</c> (64 bit, all vendors), WMI <c>AdapterRAM</c> (32 bit, wrong above 4 GB).
    /// </summary>
    private static List<GpuInfo> ReadGpus()
    {
        var wmi = new List<GpuInfo>();

        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Name, PNPDeviceID, AdapterRAM FROM Win32_VideoController");
            using var results = searcher.Get();

            foreach (var mo in results)
            {
                using (mo)
                {
                    var name = mo["Name"]?.ToString()?.Trim();
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    long vram = 0;
                    try
                    {
                        vram = Math.Max(0, Convert.ToInt64(mo["AdapterRAM"] ?? 0, CultureInfo.InvariantCulture));
                    }
                    catch
                    {
                        // ignore
                    }

                    wmi.Add(new GpuInfo(name, vram, HardwareParsers.DetectVendor(mo["PNPDeviceID"] as string, name)));
                }
            }
        }
        catch
        {
            // WMI not available
        }

        var gpus = HardwareParsers.AssignRegistryVram(wmi, ReadRegistryVram());
        var needsSmi = gpus.Count == 0 || gpus.Any(g => g.Vendor == GpuVendor.Nvidia);
        return needsSmi ? HardwareParsers.ApplyNvidiaSmi(gpus, HardwareParsers.ParseNvidiaSmi(RunNvidiaSmi())) : gpus;
    }

    private static List<(string? Description, long Bytes)> ReadRegistryVram()
    {
        var list = new List<(string? Description, long Bytes)>();

        try
        {
            using var baseKey = Registry.LocalMachine.OpenSubKey(DisplayClassKey);
            if (baseKey is null)
            {
                return list;
            }

            foreach (var subName in baseKey.GetSubKeyNames())
            {
                if (!int.TryParse(subName, out _))
                {
                    continue;
                }

                try
                {
                    using var sub = baseKey.OpenSubKey(subName);
                    var value = sub?.GetValue("HardwareInformation.qwMemorySize");
                    var description = sub?.GetValue("DriverDesc")?.ToString()?.Trim();

                    var size = value switch
                    {
                        long l => l,
                        int i => i,
                        byte[] { Length: >= 8 } bytes => BitConverter.ToInt64(bytes, 0),
                        _ => 0
                    };

                    if (size > 0)
                    {
                        list.Add((description, size));
                    }
                }
                catch
                {
                    // one sub key not readable: skip
                }
            }
        }
        catch
        {
            // registry not readable
        }

        return list;
    }

    private static string? RunNvidiaSmi()
    {
        try
        {
            var psi = new ProcessStartInfo("nvidia-smi", "--query-gpu=name,memory.total --format=csv,noheader,nounits")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(NvidiaSmiTimeoutMs))
            {
                try
                {
                    process.Kill();
                }
                catch
                {
                    // ignore
                }

                return null;
            }

            return output.GetAwaiter().GetResult();
        }
        catch
        {
            return null; // no nvidia-smi
        }
    }

    // ============================================================
    // Disks
    // ============================================================
    private static List<DiskInfo> ReadFixedDisks()
    {
        var list = new List<DiskInfo>();

        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    // Type first: IsReady on a disconnected network drive can wait for seconds
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                    {
                        continue;
                    }

                    list.Add(new DiskInfo(drive.Name, drive.VolumeLabel, drive.DriveType.ToString(), drive.TotalSize,
                        drive.AvailableFreeSpace));
                }
                catch
                {
                    // ignore
                }
            }
        }
        catch
        {
            // ignore
        }

        return list;
    }

    private static List<PhysicalDiskInfo> ReadPhysicalDisks()
    {
        var list = new List<PhysicalDiskInfo>();

        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                "SELECT FriendlyName, MediaType, Size FROM MSFT_PhysicalDisk");
            using var results = searcher.Get();

            foreach (var mo in results)
            {
                using (mo)
                {
                    var name = mo["FriendlyName"]?.ToString()?.Trim() ?? "Disk";

                    var mediaType = Convert.ToInt32(mo["MediaType"] ?? 0, CultureInfo.InvariantCulture) switch
                    {
                        3 => "HDD",
                        4 => "SSD",
                        5 => "SCM",
                        _ => "Unknown"
                    };

                    var size = Convert.ToInt64(mo["Size"] ?? 0, CultureInfo.InvariantCulture);
                    list.Add(new PhysicalDiskInfo(name, mediaType, size));
                }
            }
        }
        catch
        {
            // ignore
        }

        return list;
    }
}
