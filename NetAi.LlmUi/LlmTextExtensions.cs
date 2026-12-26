using Microsoft.Extensions.Localization;
using NetAi.LlmCore;

namespace NetAi.LlmUi;

public static class LlmTextExtensions
{
    /// <summary>Translates a text from NetAi.LlmCore (its format is the key in Resources.resx).</summary>
    public static string T(this IStringLocalizer loc, LlmText text)
    {
        ArgumentNullException.ThrowIfNull(loc);
        ArgumentNullException.ThrowIfNull(text);
        return loc[text.Format, text.Args];
    }
}
