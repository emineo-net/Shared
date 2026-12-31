using NetAi.LlmCore.Hardware;
using NetAi.LlmCore.Llama;

namespace NetAi.LlmCore.Tiers;

/// <summary>The three ways both apps offer to run the LLM.</summary>
public enum LlmTier
{
    /// <summary>Inkling 2 Mini on the Strata engine (needs a supported graphics card).</summary>
    Strata,

    /// <summary>Qwen3.5-4B on llama-server; the build (CUDA, Vulkan, CPU) follows the hardware.</summary>
    Local,

    /// <summary>A model behind an OpenAI-compatible API the user brings along.</summary>
    Api
}

/// <summary>Whether a tier runs on this PC; when not, what is missing.</summary>
public sealed record TierFit(bool Fits, IReadOnlyList<LlmText> Missing)
{
    public static TierFit Yes { get; } = new(true, []);
}

/// <param name="Recommended">Strata when it fits, otherwise Local when it fits, otherwise Api.</param>
/// <param name="LlamaBuild">The llama.cpp build the Local tier would use.</param>
public sealed record LlmTierAssessment(TierFit Strata, TierFit Local, LlmTier Recommended, LlamaBuildChoice LlamaBuild)
{
    public TierFit Api => TierFit.Yes;

    public TierFit For(LlmTier tier)
    {
        return tier switch
        {
            LlmTier.Strata => Strata,
            LlmTier.Local => Local,
            _ => Api
        };
    }
}

/// <summary>
///     Decides which tiers run on this PC. The same rules in LetterLoom and MediaLoom; the limits are public so
///     the UI can name them.
/// </summary>
public static class LlmTierAdvisor
{
    private const long Gb = 1024L * 1024 * 1024;

    /// <summary>Strata runs Inkling 2 Mini SQ-10 from 4 GB graphics memory (the rest from RAM).</summary>
    public const int StrataMinVramGb = 4;

    public const int StrataMinRamGb = 16;

    /// <summary>Model (10.5 GB) plus room for the Strata cache.</summary>
    public const int StrataMinDiskGb = 12;

    public const int LocalMinRamGb = 8;

    /// <summary>Model (3.0 GB), image projector (0.4 GB) and llama-server (up to 0.8 GB with CUDA).</summary>
    public const int LocalMinDiskGb = 5;

    /// <param name="cudaAvailable">See <see cref="LlamaBuildSelector.Select" />.</param>
    /// <param name="freeDiskBytes">Room on the drive the model goes to; null = unknown, the emptiest drive counts.</param>
    public static LlmTierAssessment Evaluate(HardwareInfo hw, bool cudaAvailable = true, long? freeDiskBytes = null)
    {
        ArgumentNullException.ThrowIfNull(hw);

        var strata = EvaluateStrata(hw, freeDiskBytes ?? hw.MaxFreeFixedDiskBytes);
        var local = EvaluateLocal(hw, freeDiskBytes ?? hw.MaxFreeFixedDiskBytes);
        var recommended = strata.Fits ? LlmTier.Strata : local.Fits ? LlmTier.Local : LlmTier.Api;
        return new LlmTierAssessment(strata, local, recommended, LlamaBuildSelector.Select(hw, cudaAvailable));
    }

    /// <summary>
    ///     Graphics card Strata supports: NVIDIA GeForce/RTX from the 20 series on, or AMD Radeon RX 7000/9000 and Radeon AI
    ///     PRO R9700.
    /// </summary>
    public static bool IsStrataGpu(GpuInfo gpu)
    {
        ArgumentNullException.ThrowIfNull(gpu);

        var name = gpu.Name;
        var vendor = gpu.Vendor == GpuVendor.Unknown ? DetectVendorFromName(name) : gpu.Vendor;
        return vendor switch
        {
            GpuVendor.Nvidia => name.Contains("RTX", StringComparison.OrdinalIgnoreCase),
            GpuVendor.Amd => name.Contains("RX 7", StringComparison.OrdinalIgnoreCase) ||
                             name.Contains("RX 9", StringComparison.OrdinalIgnoreCase) ||
                             name.Contains("R9700", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    private static GpuVendor DetectVendorFromName(string name)
    {
        return HardwareParsers.DetectVendor(null, name);
    }

    private static TierFit EvaluateStrata(HardwareInfo hw, long freeDiskBytes)
    {
        var missing = new List<LlmText>();

        var strataGpus = hw.Gpus.Where(IsStrataGpu).OrderByDescending(g => g.VramBytes).ToList();
        if (strataGpus.Count == 0)
        {
            missing.Add(LlmText.Of("Needs an NVIDIA RTX or AMD Radeon RX 7000/9000 graphics card."));
        }
        else if (strataGpus[0].VramBytes < StrataMinVramGb * Gb)
        {
            missing.Add(LlmText.Of("Needs at least {0} GB graphics memory (found {1:0.#} GB).", StrataMinVramGb, strataGpus[0].VramGb));
        }

        AddRam(missing, hw, StrataMinRamGb);
        AddDisk(missing, freeDiskBytes, StrataMinDiskGb);
        return new TierFit(missing.Count == 0, missing);
    }

    private static TierFit EvaluateLocal(HardwareInfo hw, long freeDiskBytes)
    {
        var missing = new List<LlmText>();
        AddRam(missing, hw, LocalMinRamGb);
        AddDisk(missing, freeDiskBytes, LocalMinDiskGb);
        return new TierFit(missing.Count == 0, missing);
    }

    private static void AddRam(List<LlmText> missing, HardwareInfo hw, int minGb)
    {
        if (hw.InstalledRamGb < minGb)
        {
            missing.Add(LlmText.Of("Needs at least {0} GB RAM (found {1} GB).", minGb, hw.InstalledRamGb));
        }
    }

    private static void AddDisk(List<LlmText> missing, long freeBytes, int minGb)
    {
        if (freeBytes < minGb * Gb)
        {
            missing.Add(LlmText.Of("Needs at least {0} GB free disk space (found {1:0.#} GB).", minGb,
                freeBytes / (double)Gb));
        }
    }
}
