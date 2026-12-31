using System.Text;
using System.Text.RegularExpressions;

namespace TwitchTtsApp.Ai;

public static class AiTextCleaner
{
    private static readonly Regex ClosedThinkBlock = new(
        @"\x3Cthink\x3E.*?\x3C/think\x3E",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex UnclosedThinkBlock = new(
        @"\x3Cthink\x3E.*\z",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex ListMarker = new(
        @"^\s*(?:[-*•]\s+|\d+[.)]\s+|#{1,6}\s+)",
        RegexOptions.Compiled);

    private static readonly Regex RepeatedWhitespace = new(
        @"\s+",
        RegexOptions.Compiled);

    private static readonly Regex MarkdownLink = new(
        @"\[([^\]\r\n]*)\]\([^)\r\n]*\)",
        RegexOptions.Compiled);

    private static readonly Regex UrlPattern = new(
        @"https?://\S+|www\.\S+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex LinkRemnant = new(
        @"\[([^\]\r\n]*)\]\(",
        RegexOptions.Compiled);

    private static readonly string[] MarkdownSymbols = { "**", "*", "__", "`" };

    public static string Clean(string text, bool removeEmojis = true, bool removeLists = true)
    {
        if (string.IsNullOrEmpty(text))
            return "";

        var result = ClosedThinkBlock.Replace(text, "");
        result = UnclosedThinkBlock.Replace(result, "");

        if (removeEmojis)
            result = RemoveEmojis(result);

        if (removeLists)
        {
            var lines = result.Split('\n');
            for (var i = 0; i < lines.Length; i++)
                lines[i] = CleanLine(lines[i]);
            result = string.Join(" ", lines);
        }

        result = MarkdownLink.Replace(result, "$1");
        result = UrlPattern.Replace(result, "");
        result = LinkRemnant.Replace(result, "$1");

        result = RepeatedWhitespace.Replace(result, " ");
        return result.Trim();
    }

    public static string TrimToLastSentence(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "";

        var end = -1;
        for (var i = text.Length - 1; i >= 0; i--)
        {
            if (text[i] is '.' or '!' or '?' or '…')
            {
                if (text[i] == '.' &&
                    i > 0 && i < text.Length - 1 &&
                    char.IsDigit(text[i - 1]) && char.IsDigit(text[i + 1]))
                    continue;
                end = i;
                break;
            }
        }

        if (end < 0)
            return text;

        var cut = end + 1;
        while (cut < text.Length &&
               text[cut] is '"' or '\'' or '”' or '’' or '»' or ')' or ']')
            cut++;

        return text[..cut];
    }

    private static string CleanLine(string line)
    {
        foreach (var symbol in MarkdownSymbols)
            line = line.Replace(symbol, "");
        return ListMarker.Replace(line, "");
    }

    private static string RemoveEmojis(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if (!IsEmoji(rune))
                builder.Append(rune.ToString());
        }
        return builder.ToString();
    }

    private static bool IsEmoji(Rune rune)
    {
        var value = rune.Value;
        return value switch
        {
            >= 0x1F000 and <= 0x1FAFF => true, // pictogramas, emoticones, transporte y simbolos suplementarios
            >= 0x2600 and <= 0x27BF => true,   // simbolos miscelaneos y dingbats
            >= 0x2B00 and <= 0x2BFF => true,   // simbolos miscelaneos y flechas
            >= 0x231A and <= 0x231B => true,   // reloj de mano / reloj de arena
            >= 0x23E9 and <= 0x23F3 => true,   // simbolos de reproduccion y otros
            >= 0x23F8 and <= 0x23FA => true,   // pausa, stop, rec
            0xFE0E or 0xFE0F or 0x20E3 => true, // selectores de variacion y keycap
            >= 0xE0100 and <= 0xE01EF => true, // selectores de variacion suplementarios
            0x200D => true,                    // zero width joiner (ZWJ)
            _ => false
        };
    }
}
