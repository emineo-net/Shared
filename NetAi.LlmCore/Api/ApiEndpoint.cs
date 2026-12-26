using System.Text.Json.Serialization;

namespace NetAi.LlmCore.Api;

/// <summary>
///     A saved own API model (bring your own): provider template, URL, model and the key encrypted with
///     <see cref="ApiKeyProtector" />. The apps keep a list of these in settings.json; one of them is active.
/// </summary>
public sealed class ApiEndpoint
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Name the user sees in the list, e.g. "OpenRouter".</summary>
    public string Name { get; set; } = "";

    /// <summary>Id from <see cref="ApiProviderCatalog" />; <see cref="ApiProviderCatalog.CustomId" /> for an own URL.</summary>
    public string ProviderId { get; set; } = ApiProviderCatalog.CustomId;

    /// <summary>Stored form ".../v1/" (see <see cref="ApiUrl.ToCanonical" />).</summary>
    public string BaseUrl { get; set; } = "";

    public string Model { get; set; } = "";

    /// <summary>Encrypted key (Base64 of DPAPI data); null = no key.</summary>
    public string? ProtectedKey { get; set; }

    [JsonIgnore] public bool HasKey => !string.IsNullOrWhiteSpace(ProtectedKey);

    /// <summary>URL and model are set; the key may be missing (local servers need none).</summary>
    [JsonIgnore] public bool IsComplete => ApiUrl.IsValid(BaseUrl) && !string.IsNullOrWhiteSpace(Model);

    [JsonIgnore] public ApiProvider Provider => ApiProviderCatalog.Find(ProviderId) ?? ApiProviderCatalog.Custom;

    /// <summary>The key in plain text, or null (none, or encrypted on another PC).</summary>
    public string? GetKey()
    {
        return ApiKeyProtector.Unprotect(ProtectedKey);
    }

    public void SetKey(string? key)
    {
        ProtectedKey = ApiKeyProtector.Protect(key);
    }

    public ApiEndpoint Clone()
    {
        return new ApiEndpoint
        {
            Id = Id,
            Name = Name,
            ProviderId = ProviderId,
            BaseUrl = BaseUrl,
            Model = Model,
            ProtectedKey = ProtectedKey
        };
    }

    /// <summary>New entry from a template (URL from the template, no model yet).</summary>
    public static ApiEndpoint FromProvider(ApiProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        return new ApiEndpoint { Name = provider.IsCustom ? "" : provider.Name, ProviderId = provider.Id, BaseUrl = provider.BaseUrl };
    }

    /// <summary>
    ///     Entry from the single API fields of older versions (URL, model, key in plain text); null when they hold nothing.
    /// </summary>
    public static ApiEndpoint? FromLegacy(string? url, string? model, string? key)
    {
        if (string.IsNullOrWhiteSpace(url) && string.IsNullOrWhiteSpace(model))
        {
            return null;
        }

        var provider = ApiProviderCatalog.Guess(url);
        var endpoint = new ApiEndpoint
        {
            ProviderId = provider.Id,
            Name = provider.IsCustom ? HostOf(url) ?? "API" : provider.Name,
            BaseUrl = string.IsNullOrWhiteSpace(url) ? "" : ApiUrl.ToCanonical(url),
            Model = model?.Trim() ?? ""
        };
        endpoint.SetKey(key);
        return endpoint;
    }

    private static string? HostOf(string? url)
    {
        return Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) ? uri.Host : null;
    }
}
