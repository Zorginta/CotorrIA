namespace TwitchTtsApp.Ai;

public static class AiUserNotes
{
    private const int MaxNoteLength = 500;
    private const int MaxMentionedNotes = 2;

    private static bool EsCaracterUsuario(char c) =>
        c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_';

    public static List<string> FindMentions(string? messageText)
    {
        var mentions = new List<string>();
        if (string.IsNullOrEmpty(messageText))
            return mentions;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var i = 0;
        while (i < messageText.Length)
        {
            if (messageText[i] != '@' || (i > 0 && EsCaracterUsuario(messageText[i - 1])))
            {
                i++;
                continue;
            }

            var start = i + 1;
            var end = start;
            while (end < messageText.Length && EsCaracterUsuario(messageText[end]))
                end++;

            if (end > start)
            {
                var mention = messageText[start..end];
                if (seen.Add(mention))
                    mentions.Add(mention);
            }

            i = end > start ? end : start;
        }

        return mentions;
    }

    public static List<(string User, string Note)> FindMentionedNotes(
        string? notesText,
        string? messageText,
        string? writer,
        int max = MaxMentionedNotes)
    {
        var result = new List<(string User, string Note)>();
        if (max <= 0 || string.IsNullOrWhiteSpace(notesText) ||
            string.IsNullOrWhiteSpace(messageText))
            return result;

        var notes = Parse(notesText);
        if (notes.Count == 0)
            return result;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var writerKey = (writer ?? "").Trim().TrimStart('@').Trim();
        if (writerKey.Length > 0)
            seen.Add(writerKey);

        foreach (var mention in FindMentions(messageText))
        {
            if (result.Count >= max)
                break;
            if (!seen.Add(mention))
                continue;
            if (!notes.TryGetValue(mention, out var note) || string.IsNullOrWhiteSpace(note))
                continue;

            result.Add((mention, note));
        }

        return result;
    }

    public static Dictionary<string, string> Parse(string? text)
    {
        var notes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(text))
            return notes;

        try
        {
            foreach (var rawLine in text.Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.Length == 0)
                    continue;

                var separator = line.IndexOf(':');
                if (separator < 0)
                    continue;

                var user = line[..separator].Trim().TrimStart('@').Trim();
                var note = line[(separator + 1)..].Trim();
                if (user.Length == 0 || note.Length == 0)
                    continue;

                if (note.Length > MaxNoteLength)
                    note = note[..MaxNoteLength];

                notes[user] = note;
            }
        }
        catch (Exception)
        {
        }

        return notes;
    }

    public static bool TryGet(string? text, string? user, out string note)
    {
        note = "";
        if (string.IsNullOrWhiteSpace(user))
            return false;

        var key = user.Trim().TrimStart('@').Trim();
        if (key.Length == 0)
            return false;

        var notes = Parse(text);
        if (!notes.TryGetValue(key, out var found) || string.IsNullOrEmpty(found))
            return false;

        note = found;
        return true;
    }
}
