using System.Text.Json;
using NetAi.LlmCore.Llama;

namespace NetAi.LlmCore.Downloads;

/// <summary>One pinned download (same fields as an entry of SmartMediaOrganizer's <c>download-manifest.json</c>).</summary>
public sealed record LlmDownload
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";

    /// <summary>File name in the target folder and in an offline package.</summary>
    public string FileName { get; init; } = "";

    /// <summary>Folder inside an offline package: "llama-server" or "models".</summary>
    public string Target { get; init; } = "";

    public long Size { get; init; }
    public string Sha256 { get; init; } = "";
    public string? License { get; init; }
    public IReadOnlyList<string> Urls { get; init; } = [];

    public string Url => Urls[0];
}

/// <summary>
///     The LLM files both apps download, from the embedded <c>llm-downloads.json</c>: llama.cpp builds (CPU, Vulkan,
///     CUDA plus runtime), Qwen3.5-4B with its image projector for llama-server, Inkling 2 Mini for Strata.
/// </summary>
public static class LlmDownloads
{
    public const string LlamaCpuKey = "llama-cpu";
    public const string LlamaVulkanKey = "llama-vulkan";
    public const string LlamaCudaKey = "llama-cuda";
    public const string LlamaCudaRuntimeKey = "llama-cudart";
    public const string LocalModelKey = "qwen35-4b";
    public const string LocalProjectorKey = "qwen35-4b-mmproj";
    public const string StrataModelKey = "inkling-2-mini";

    private static readonly Lazy<CatalogFile> Catalog = new(LoadEmbedded);

    /// <summary>Tag of the pinned llama.cpp release, e.g. "b13683".</summary>
    public static string LlamaBuild => Catalog.Value.LlamaBuild;

    /// <summary>CUDA version of the pinned CUDA build; the driver must support at least this one.</summary>
    public static Version LlamaCudaVersion => Version.Parse(Catalog.Value.LlamaCudaVersion);

    public static IReadOnlyList<LlmDownload> All => Catalog.Value.Entries;

    /// <summary>GGUF model of the Local tier.</summary>
    public static LlmDownload LocalModel => Get(LocalModelKey);

    /// <summary>Image projector (mmproj) of <see cref="LocalModel" />, for apps that send images.</summary>
    public static LlmDownload LocalProjector => Get(LocalProjectorKey);

    /// <summary>.strata model of the Strata tier.</summary>
    public static LlmDownload StrataModel => Get(StrataModelKey);

    public static LlmDownload Get(string key)
    {
        return Catalog.Value.Entries.FirstOrDefault(e => e.Key == key)
               ?? throw new KeyNotFoundException($"No entry '{key}' in llm-downloads.json.");
    }

    public static LlmDownload? FindByFileName(string fileName)
    {
        return Catalog.Value.Entries.FirstOrDefault(e => string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The ZIPs of a llama.cpp build, in install order (CUDA: build, then runtime DLLs into the same folder).</summary>
    public static IReadOnlyList<LlmDownload> ForLlamaBuild(LlamaBuildKind kind)
    {
        return kind switch
        {
            LlamaBuildKind.Cuda => [Get(LlamaCudaKey), Get(LlamaCudaRuntimeKey)],
            LlamaBuildKind.Vulkan => [Get(LlamaVulkanKey)],
            _ => [Get(LlamaCpuKey)]
        };
    }

    /// <summary>Folder name for one build ("b13683-cuda"), so no DLLs of another build lie next to it.</summary>
    public static string LlamaFolderName(LlamaBuildKind kind)
    {
        return $"{LlamaBuild}-{kind.ToString().ToLowerInvariant()}";
    }

    internal static CatalogFile Parse(Stream json)
    {
        var file = JsonSerializer.Deserialize<CatalogFile>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });

        return file ?? throw new InvalidDataException("llm-downloads.json is empty.");
    }

    private static CatalogFile LoadEmbedded()
    {
        using var stream = typeof(LlmDownloads).Assembly.GetManifestResourceStream("NetAi.LlmCore.llm-downloads.json")
                           ?? throw new InvalidOperationException("llm-downloads.json is not embedded.");
        return Parse(stream);
    }

    internal sealed class CatalogFile
    {
        public string LlamaBuild { get; init; } = "";
        public string LlamaCudaVersion { get; init; } = "";
        public List<LlmDownload> Entries { get; init; } = [];
    }
}
