using System.Globalization;
using System.Text;

namespace StudyLife.App.Core;

/// <summary>
/// The spoken description of the Android home screen widget. The widget is one tap target (it opens the app), so
/// TalkBack reads one sentence instead of five separate texts. The texts of the widget carry decorative glyphs
/// (a sparkle, a flame, an arrow, a coffee cup) that a screen reader would announce by their Unicode names; they
/// are dropped here. The texts themselves are the localised ones the widget shows.
/// </summary>
public static class WidgetDescription
{
    /// <summary>The text without symbols and pictographs, the middle dot turned into a comma, white space
    /// collapsed. Letters, digits and punctuation stay.</summary>
    public static string WithoutGlyphs(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var kept = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            switch (Rune.GetUnicodeCategory(rune))
            {
                case UnicodeCategory.OtherSymbol:
                case UnicodeCategory.MathSymbol:
                case UnicodeCategory.ModifierSymbol:
                case UnicodeCategory.Format:
                    continue;
            }
            // Variation selectors (the emoji presentation of a symbol) are marks, not words.
            if (rune.Value is >= 0xFE00 and <= 0xFE0F) continue;
            kept.Append(rune.Value == 0x00B7 ? ',' : rune.ToString());
        }
        var words = kept.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words).Replace(" ,", ",").Trim(',', ' ');
    }

    /// <summary>One sentence from the parts the widget shows, in reading order; empty parts are skipped.</summary>
    public static string Compose(params string?[] parts)
    {
        var spoken = parts.Select(WithoutGlyphs).Where(part => part.Length > 0).ToList();
        // A part that already ends in a full stop does not get a second one before the next part.
        return string.Join(". ", spoken.Select((part, i) => i < spoken.Count - 1 ? part.TrimEnd('.') : part));
    }
}