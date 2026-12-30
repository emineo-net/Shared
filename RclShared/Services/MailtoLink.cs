namespace RclShared.Services;

/// <summary>Builds the email links of the desktop apps (contact form, "Report AI content").</summary>
public static class MailtoLink
{
    /// <summary>Windows opens links only up to about 2000 characters.</summary>
    public const int MaxLength = 2000;

    /// <summary>The email link, never longer than <see cref="MaxLength" />. Shortened: the body did not fit completely.</summary>
    public static (string Uri, bool Shortened) Build(string recipient, string subject, string body)
    {
        var start = $"mailto:{recipient}?subject={Uri.EscapeDataString(subject)}&body=";
        var fitting = Shorten(body, MaxLength - start.Length);
        return (start + Uri.EscapeDataString(fitting), fitting != body);
    }

    /// <summary>Counted as encoded in the link: a Cyrillic letter takes 6 characters there, a Hindi one 9.</summary>
    /// <param name="left">Characters left in the link.</param>
    public static string Shorten(string text, int left)
    {
        const string ellipsis = "…";
        if (Uri.EscapeDataString(text).Length <= left)
        {
            return text;
        }

        left -= Uri.EscapeDataString(ellipsis).Length;
        var end = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            left -= Uri.EscapeDataString(rune.ToString()).Length;
            if (left < 0)
            {
                break;
            }

            end += rune.Utf16SequenceLength;
        }

        return text[..end] + ellipsis;
    }
}
