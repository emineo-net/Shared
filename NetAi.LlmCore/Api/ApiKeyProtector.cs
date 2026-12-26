using System.Security.Cryptography;
using System.Text;

namespace NetAi.LlmCore.Api;

/// <summary>
///     Encrypts API keys for settings.json with DPAPI (current Windows user). A key encrypted on another PC or by
///     another user (e.g. portable install on a USB stick) cannot be read: it counts as missing and the user enters it
///     again.
/// </summary>
public static class ApiKeyProtector
{
    private static readonly byte[] Entropy = "NetAi.LlmCore.ApiKey.v1"u8.ToArray();

    /// <summary>Base64 of the encrypted key; null for an empty key.</summary>
    public static string? Protect(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Trim()), Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(data);
    }

    /// <summary>The key, or null when there is none or it cannot be decrypted here.</summary>
    public static string? Unprotect(string? protectedKey)
    {
        if (string.IsNullOrWhiteSpace(protectedKey))
        {
            return null;
        }

        try
        {
            var data = ProtectedData.Unprotect(Convert.FromBase64String(protectedKey), Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(data);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null;
        }
    }
}
