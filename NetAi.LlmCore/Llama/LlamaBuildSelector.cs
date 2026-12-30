using NetAi.LlmCore.Downloads;
using NetAi.LlmCore.Hardware;

namespace NetAi.LlmCore.Llama;

/// <summary>The llama.cpp builds both apps install (all from the pinned release in <see cref="LlmDownloads" />).</summary>
public enum LlamaBuildKind
{
    Cpu,
    Vulkan,
    Cuda
}

/// <param name="Reason">Why this build, for the UI (translated by the app, see <see cref="LlmText" />).</param>
public sealed record LlamaBuildChoice(LlamaBuildKind Kind, LlmText Reason);

/// <summary>
///     Picks the llama.cpp build for the hardware: CUDA (NVIDIA with a driver for the pinned CUDA version) → Vulkan (any
///     graphics card with enough memory and a Vulkan driver) → CPU.
/// </summary>
public static class LlamaBuildSelector
{
    private const long Gb = 1024L * 1024 * 1024;

    /// <summary>
    ///     Below this graphics memory GPU offload does not pay off. Leaves out integrated GPUs that report shared memory
    ///     (often 0.5-2 GB): there the CPU build is usually faster and more stable.
    /// </summary>
    public const int MinVramGbForGpu = 4;

    /// <param name="cudaAvailable">
    ///     False when the app has no CUDA build to offer (Microsoft Store package: only CPU and Vulkan are inside); NVIDIA
    ///     cards then use Vulkan.
    /// </param>
    public static LlamaBuildChoice Select(HardwareInfo hw, bool cudaAvailable = true)
    {
        ArgumentNullException.ThrowIfNull(hw);

        var cudaVersion = LlmDownloads.LlamaCudaVersion;
        var nvidia = hw.Gpus.Where(g => g.Vendor == GpuVendor.Nvidia).OrderByDescending(g => g.VramBytes).FirstOrDefault();
        if (cudaAvailable && nvidia is not null && nvidia.VramBytes >= MinVramGbForGpu * Gb && hw.Runtimes.CudaDriverVersion is { } driver &&
            driver >= cudaVersion)
        {
            return new LlamaBuildChoice(LlamaBuildKind.Cuda, LlmText.Of("CUDA build for {0}.", nvidia.Name));
        }

        var gpu = hw.Gpus
            .Where(g => g.Vendor is GpuVendor.Nvidia or GpuVendor.Amd or GpuVendor.Intel)
            .OrderByDescending(g => g.VramBytes)
            .FirstOrDefault();

        if (gpu is not null && gpu.VramBytes >= MinVramGbForGpu * Gb && hw.Runtimes.HasVulkan)
        {
            return cudaAvailable && gpu.Vendor == GpuVendor.Nvidia
                ? new LlamaBuildChoice(LlamaBuildKind.Vulkan,
                    LlmText.Of("Vulkan build for {0}: CUDA driver missing or older than {1}.", gpu.Name, cudaVersion.ToString()))
                : new LlamaBuildChoice(LlamaBuildKind.Vulkan, LlmText.Of("Vulkan build for {0}.", gpu.Name));
        }

        if (gpu is null)
        {
            return new LlamaBuildChoice(LlamaBuildKind.Cpu, LlmText.Of("CPU build: no suitable graphics card found."));
        }

        return gpu.VramBytes < MinVramGbForGpu * Gb
            ? new LlamaBuildChoice(LlamaBuildKind.Cpu,
                LlmText.Of("CPU build: {0} has less than {1} GB graphics memory.", gpu.Name, MinVramGbForGpu))
            : new LlamaBuildChoice(LlamaBuildKind.Cpu, LlmText.Of("CPU build: no CUDA or Vulkan driver for {0}.", gpu.Name));
    }

    public static string DisplayName(LlamaBuildKind kind)
    {
        return kind switch
        {
            LlamaBuildKind.Cuda => "CUDA",
            LlamaBuildKind.Vulkan => "Vulkan",
            _ => "CPU"
        };
    }
}
