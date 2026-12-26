namespace NetAi.LlmCore.Api;

/// <summary>URL forms of OpenAI-compatible endpoints, the same in both apps.</summary>
public static class ApiUrl
{
    /// <summary>
    ///     Base for requests: the clients append "v1/..." themselves, so a trailing "/v1" is removed.
    ///     "https://api.openai.com/v1/" and "https://api.openai.com" give the same base "https://api.openai.com/".
    /// </summary>
    public static string NormalizeBase(string url)
    {
        ArgumentNullException.ThrowIfNull(url);

        var trimmed = url.Trim().TrimEnd('/');
        if (trimmed.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^3];
        }

        return trimmed + "/";
    }

    /// <summary>Stored form ".../v1/" (base plus "v1/").</summary>
    public static string ToCanonical(string url)
    {
        return NormalizeBase(url) + "v1/";
    }

    /// <summary>True for an absolute http(s) URL.</summary>
    public static bool IsValid(string? url)
    {
        return !string.IsNullOrWhiteSpace(url) &&
               Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}
