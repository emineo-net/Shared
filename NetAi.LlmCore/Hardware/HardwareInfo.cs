using System.Runtime.InteropServices;

namespace NetAi.LlmCore.Hardware;

/// <summary>Graphics card maker, from the PCI vendor id (or the name when there is none).</summary>
public enum GpuVendor
{
    Unknown,
    Nvidia,
    Amd,
    Intel,

    /// <summary>Known, but of no use for LLMs (virtual adapters, remote desktop).</summary>
    Other
}

/// <summary>
///     GPU runtimes present on this PC. Says more than the vendor alone: an NVIDIA card without driver cannot run CUDA,
///     and the driver version decides which CUDA builds run.
/// </summary>
/// <param name="HasCudaDriver"><c>nvcuda.dll</c> can be loaded.</param>
/// <param name="CudaDriverVersion">Highest CUDA version the driver supports (e.g. 12.4), otherwise <c>null</c>.</param>
/// <param name="HasVulkan"><c>vulkan-1.dll</c> can be loaded.</param>
public sealed record GpuRuntimes(bool HasCudaDriver, Version? CudaDriverVersion, bool HasVulkan)
{
    public static GpuRuntimes None { get; } = new(false, null, false);
}

public sealed record DiskInfo(string Name, string Label, string DriveType, long TotalBytes, long FreeBytes)
{
    public double TotalGb => TotalBytes / 1024d / 1024d / 1024d;
    public double FreeGb => FreeBytes / 1024d / 1024d / 1024d;
}

/// <param name="Name">Name from the driver, e.g. "NVIDIA GeForce RTX 4070".</param>
/// <param name="VramBytes">Dedicated graphics memory; 0 = unknown or integrated GPU without own memory.</param>
/// <param name="Vendor">Maker of the card.</param>
public sealed record GpuInfo(string Name, long VramBytes, GpuVendor Vendor = GpuVendor.Unknown)
{
    public double VramGb => VramBytes / 1024d / 1024d / 1024d;
}

public sealed record PhysicalDiskInfo(string Name, string MediaType, long SizeBytes)
{
    public double SizeGb => SizeBytes / 1024d / 1024d / 1024d;
}

/// <summary>Snapshot of the hardware that matters for local LLMs.</summary>
public sealed class HardwareInfo
{
    public string CpuName { get; init; } = "Unknown";
    public Architecture CpuArchitecture { get; init; } = RuntimeInformation.OSArchitecture;
    public int LogicalProcessors { get; init; } = Environment.ProcessorCount;

    /// <summary>Physical cores; falls back to <see cref="LogicalProcessors" /> when unknown.</summary>
    public int PhysicalCores { get; init; } = Environment.ProcessorCount;

    public long TotalRamBytes { get; init; }
    public long AvailableRamBytes { get; init; }

    /// <summary>
    ///     Memory as installed, for "at least 16 GB" rules: Windows reports less (<see cref="TotalRamBytes" />, e.g. 15.8
    ///     of 16 GB), because hardware reserves a part. Rounded up to the next 4 GB; 0 = unknown.
    /// </summary>
    public int InstalledRamGb => (int)Math.Ceiling(TotalRamBytes / (4d * 1024 * 1024 * 1024)) * 4;

    public IReadOnlyList<GpuInfo> Gpus { get; init; } = Array.Empty<GpuInfo>();
    public GpuRuntimes Runtimes { get; init; } = GpuRuntimes.None;
    public IReadOnlyList<DiskInfo> FixedDisks { get; init; } = Array.Empty<DiskInfo>();
    public IReadOnlyList<PhysicalDiskInfo> PhysicalDisks { get; init; } = Array.Empty<PhysicalDiskInfo>();

    public long TotalVramBytes => Gpus.Sum(g => g.VramBytes);

    /// <summary>The GPU with the most memory, or <c>null</c> when none was found.</summary>
    public GpuInfo? PrimaryGpu => Gpus.OrderByDescending(g => g.VramBytes).FirstOrDefault();

    /// <summary>Memory of the largest GPU (several GPUs are not added up on purpose).</summary>
    public long MaxVramBytes => PrimaryGpu?.VramBytes ?? 0;

    public long MaxFreeFixedDiskBytes => FixedDisks.Count == 0 ? 0 : FixedDisks.Max(d => d.FreeBytes);
    public long TotalFixedDiskBytes => FixedDisks.Sum(d => d.TotalBytes);
    public long FreeFixedDiskBytes => FixedDisks.Sum(d => d.FreeBytes);

    public bool HasGpu(GpuVendor vendor)
    {
        return Gpus.Any(g => g.Vendor == vendor);
    }

    public bool HasEnough(long requiredRamBytes, long requiredDiskBytes)
    {
        return TotalRamBytes >= requiredRamBytes && MaxFreeFixedDiskBytes >= requiredDiskBytes;
    }
}
