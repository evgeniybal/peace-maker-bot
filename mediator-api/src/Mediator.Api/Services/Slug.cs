using System.Text.RegularExpressions;

namespace Mediator.Api.Services;

// C# port of mediator-ai's safe_filename (wiki_writer.py) MINUS the ".md"
// suffix: same normalization so the slug computed here matches what the AI
// service would compute. Keep the two in sync.
public static partial class Slug
{
    public static string Make(string raw)
    {
        var stem = raw.Trim().ToLowerInvariant().Replace("ё", "е");
        stem = WhitespaceUnderscore().Replace(stem, "-");
        stem = NonWord().Replace(stem, "");
        stem = MultiDash().Replace(stem, "-").Trim('-');
        return stem;
    }

    [GeneratedRegex(@"[\s_]+")] private static partial Regex WhitespaceUnderscore();
    [GeneratedRegex(@"[^\w\-]")] private static partial Regex NonWord();
    [GeneratedRegex(@"-{2,}")] private static partial Regex MultiDash();
}
