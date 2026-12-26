using System.Globalization;

namespace NetAi.LlmCore;

/// <summary>
///     A text for the UI that the app translates: <see cref="Format" /> is the English source text and at the same time
///     the key in <c>RclShared.Localization.Resources</c>, so the apps show it with <c>Loc[text.Format, text.Args]</c>.
///     Every format used here must be in <c>Resources.resx</c>.
/// </summary>
public sealed record LlmText(string Format, object[] Args)
{
    public static LlmText Of(string format, params object[] args)
    {
        return new LlmText(format, args);
    }

    /// <summary>Untranslated text (logs, tests).</summary>
    public override string ToString()
    {
        return Args.Length == 0 ? Format : string.Format(CultureInfo.InvariantCulture, Format, Args);
    }
}
