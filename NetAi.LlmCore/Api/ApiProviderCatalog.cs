using System.Text.Json;

namespace NetAi.LlmCore.Api;

/// <summary>Template for an own API entry.</summary>
/// <param name="BaseUrl">Stored form ".../v1/"; empty for <see cref="ApiProviderCatalog.CustomId" />.</param>
/// <param name="NeedsKey">False for local servers (Ollama, LM Studio) and the custom entry (key optional).</param>
/// <param name="KeyUrl">Page where the user gets a key, or null.</param>
public sealed record ApiProvider(string Id, string Name, string BaseUrl, bool NeedsKey, string? KeyUrl)
{
    public bool IsCustom => Id == ApiProviderCatalog.CustomId;
}

/// <summary>Provider templates from the embedded <c>llm-providers.json</c>.</summary>
public static class ApiProviderCatalog
{
    public const string CustomId = "custom";

    private static readonly Lazy<IReadOnlyList<ApiProvider>> Providers = new(LoadEmbedded);

    /// <summary>All templates in display order; <see cref="CustomId" /> is last.</summary>
    public static IReadOnlyList<ApiProvider> All => Providers.Value;

    public static ApiProvider Custom => Find(CustomId)!;

    public static ApiProvider? Find(string? id)
    {
        return Providers.Value.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The template whose base URL matches <paramref name="url" /> (any form), otherwise the custom one.</summary>
    public static ApiProvider Guess(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return Custom;
        }

        var canonical = ApiUrl.ToCanonical(url);
        return Providers.Value.FirstOrDefault(p => !p.IsCustom &&
                                                   string.Equals(p.BaseUrl, canonical, StringComparison.OrdinalIgnoreCase))
               ?? Custom;
    }

    internal static IReadOnlyList<ApiProvider> Parse(Stream json)
    {
        var file = JsonSerializer.Deserialize<ProvidersFile>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });

        var list = file?.Providers ?? [];
        if (!list.Any(p => p.Id == CustomId))
        {
            throw new InvalidDataException($"llm-providers.json has no '{CustomId}' entry.");
        }

        return list.Where(p => p.Id != CustomId).Concat(list.Where(p => p.Id == CustomId)).ToList();
    }

    private static IReadOnlyList<ApiProvider> LoadEmbedded()
    {
        using var stream = typeof(ApiProviderCatalog).Assembly.GetManifestResourceStream("NetAi.LlmCore.llm-providers.json")
                           ?? throw new InvalidOperationException("llm-providers.json is not embedded.");
        return Parse(stream);
    }

    private sealed class ProvidersFile
    {
        public List<ApiProvider> Providers { get; init; } = [];
    }
}
