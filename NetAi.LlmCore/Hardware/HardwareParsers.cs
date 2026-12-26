using System.Globalization;

namespace NetAi.LlmCore.Hardware;

/// <summary>Pure parse and match functions of the hardware detection (no system access, so testable).</summary>
internal static class HardwareParsers
{
    /// <summary>
    ///     Vendor from the PnP device id (e.g. <c>PCI\VEN_10DE&amp;DEV_2786...</c>), otherwise from the name. Non-PCI devices
    ///     (<c>ROOT\</c>, <c>SWD\</c>: virtual adapters, remote desktop) count as <see cref="GpuVendor.Other" />.
    /// </summary>
    public static GpuVendor DetectVendor(string? pnpDeviceId, string? name)
    {
        if (!string.IsNullOrWhiteSpace(pnpDeviceId))
        {
            var id = pnpDeviceId.ToUpperInvariant();
            if (id.Contains("VEN_10DE", StringComparison.Ordinal))
            {
                return GpuVendor.Nvidia;
            }

            if (id.Contains("VEN_1002", StringComparison.Ordinal) || id.Contains("VEN_1022", StringComparison.Ordinal))
            {
                return GpuVendor.Amd;
            }

            if (id.Contains("VEN_8086", StringComparison.Ordinal))
            {
                return GpuVendor.Intel;
            }

            return GpuVendor.Other;
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return GpuVendor.Unknown;
        }

        if (name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || name.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Quadro", StringComparison.OrdinalIgnoreCase))
        {
            return GpuVendor.Nvidia;
        }

        if (name.Contains("AMD", StringComparison.OrdinalIgnoreCase) || name.Contains("Radeon", StringComparison.OrdinalIgnoreCase))
        {
            return GpuVendor.Amd;
        }

        return name.Contains("Intel", StringComparison.OrdinalIgnoreCase) ? GpuVendor.Intel : GpuVendor.Unknown;
    }

    /// <summary>
    ///     Output of <c>nvidia-smi --query-gpu=name,memory.total --format=csv,noheader,nounits</c>, one line per GPU,
    ///     e.g. <c>NVIDIA GeForce RTX 4070, 12282</c> (MiB).
    /// </summary>
    public static IReadOnlyList<(string Name, long VramMb)> ParseNvidiaSmi(string? output)
    {
        var result = new List<(string, long)>();
        if (string.IsNullOrWhiteSpace(output))
        {
            return result;
        }

        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var comma = line.LastIndexOf(',');
            if (comma <= 0)
            {
                continue;
            }

            var name = line[..comma].Trim();
            var memory = line[(comma + 1)..].Trim();

            if (name.Length > 0 && long.TryParse(memory, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mb) && mb > 0)
            {
                result.Add((name, mb));
            }
        }

        return result;
    }

    /// <summary>Converts the value of <c>cuDriverGetVersion</c>: 1000 * major + 10 * minor (12040 = 12.4, 13000 = 13.0).</summary>
    public static Version? DecodeCudaDriverVersion(int value)
    {
        return value > 0 ? new Version(value / 1000, value % 1000 / 10) : null;
    }

    /// <summary>WMI AdapterRAM is a UInt32: values just under 4 GB mean "overflowed / capped".</summary>
    public static bool IsCappedAdapterRam(long bytes)
    {
        return bytes >= 0xF000_0000L && bytes <= uint.MaxValue;
    }

    /// <summary>
    ///     Gives the GPUs from WMI the 64-bit memory size from the registry (<c>HardwareInformation.qwMemorySize</c>). First
    ///     by exact driver name; GPUs without a name match only get the largest unused registry value when their WMI value
    ///     is capped at ~4 GB. Without WMI GPUs the largest registry value becomes one GPU.
    /// </summary>
    public static List<GpuInfo> AssignRegistryVram(IReadOnlyList<GpuInfo> wmiGpus, IReadOnlyList<(string? Description, long Bytes)> registry)
    {
        var gpus = wmiGpus.ToList();

        if (gpus.Count == 0)
        {
            var best = registry.Where(r => r.Bytes > 0).OrderByDescending(r => r.Bytes).FirstOrDefault();
            if (best.Bytes > 0)
            {
                var name = string.IsNullOrWhiteSpace(best.Description) ? "GPU (Registry)" : best.Description!;
                gpus.Add(new GpuInfo(name, best.Bytes, DetectVendor(null, name)));
            }

            return gpus;
        }

        var used = new HashSet<int>();
        var updated = new HashSet<int>();

        for (var i = 0; i < gpus.Count; i++)
        {
            for (var r = 0; r < registry.Count; r++)
            {
                if (!used.Contains(r) && registry[r].Bytes > gpus[i].VramBytes &&
                    string.Equals(registry[r].Description, gpus[i].Name, StringComparison.OrdinalIgnoreCase))
                {
                    used.Add(r);
                    updated.Add(i);
                    gpus[i] = gpus[i] with { VramBytes = registry[r].Bytes };
                    break;
                }
            }
        }

        for (var i = 0; i < gpus.Count; i++)
        {
            if (updated.Contains(i) || !IsCappedAdapterRam(gpus[i].VramBytes))
            {
                continue;
            }

            var best = -1;
            for (var r = 0; r < registry.Count; r++)
            {
                if (!used.Contains(r) && registry[r].Bytes > gpus[i].VramBytes && (best < 0 || registry[r].Bytes > registry[best].Bytes))
                {
                    best = r;
                }
            }

            if (best >= 0)
            {
                used.Add(best);
                gpus[i] = gpus[i] with { VramBytes = registry[best].Bytes };
            }
        }

        return gpus;
    }

    /// <summary>nvidia-smi knows the exact memory of NVIDIA cards: it wins over WMI and registry for matching names.</summary>
    public static List<GpuInfo> ApplyNvidiaSmi(IReadOnlyList<GpuInfo> gpus, IReadOnlyList<(string Name, long VramMb)> smi)
    {
        var result = gpus
            .Select(g =>
            {
                if (g.Vendor != GpuVendor.Nvidia)
                {
                    return g;
                }

                var match = smi.FirstOrDefault(s => string.Equals(s.Name, g.Name, StringComparison.OrdinalIgnoreCase));
                return match.VramMb > 0 ? g with { VramBytes = match.VramMb * 1024 * 1024 } : g;
            })
            .ToList();

        if (result.Count == 0)
        {
            result.AddRange(smi.Select(s => new GpuInfo(s.Name, s.VramMb * 1024 * 1024, GpuVendor.Nvidia)));
        }

        return result;
    }
}
