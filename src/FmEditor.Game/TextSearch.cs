using System.Globalization;
using System.Text;

namespace FmEditor.Game;

/// <summary>Search that ignores case and accents, so "bonmati" finds "Bonmatí" and "odegaard" finds "Ødegaard".</summary>
public static class TextSearch
{
    public static string Fold(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            // These letters have no separate accent mark to strip.
            sb.Append(char.ToLowerInvariant(c) switch
            {
                'ø' => "o", 'ł' => "l", 'đ' => "d", 'ð' => "d", 'ß' => "ss", 'æ' => "ae", 'œ' => "oe", 'þ' => "th", 'ı' => "i",
                var other => other.ToString(),
            });
        }
        return sb.ToString();
    }
}
