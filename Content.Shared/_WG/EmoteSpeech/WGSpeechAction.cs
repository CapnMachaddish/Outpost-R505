namespace Content.Shared._WG.EmoteSpeech;

/// <summary>
/// An action typed before speech, which takes the place of the speech verb: <c>sighs*Hey, where is everyone?</c> or
/// <c>*sighs* Hey, where is everyone?</c> shows as <c>Name sighs, "Hey, where is everyone?"</c>.
/// </summary>
/// <remarks>
/// Without a leading asterisk the message must hold exactly one, so a word set off as <c>*really*</c> in the middle of
/// a line is left alone. Both the action and the speech must have something in them.
/// </remarks>
public static class WGSpeechAction
{
    public const char Marker = '*';

    /// <summary>Splits <paramref name="message"/> into an action and the speech after it; false when it has no action.</summary>
    public static bool TrySplit(string message, out string action, out string speech)
    {
        action = string.Empty;
        speech = string.Empty;

        var text = message.Trim();
        int start, end;
        if (text.Length > 0 && text[0] == Marker)
        {
            start = 1;
            end = text.IndexOf(Marker, 1);
        }
        else
        {
            start = 0;
            end = text.IndexOf(Marker);
            if (end >= 0 && text.IndexOf(Marker, end + 1) >= 0)
                return false;
        }

        if (end < 0)
            return false;

        action = Tidy(text[start..end]);
        speech = text[(end + 1)..].Trim();
        return action.Length > 0 && speech.Length > 0;
    }

    /// <summary>
    /// The action as it reads after a name: no trailing comma or full stop, since the wrap puts its own comma there,
    /// and lower case at the start unless it begins with a word in capitals, such as "ID".
    /// </summary>
    private static string Tidy(string action)
    {
        action = action.Trim().TrimEnd(',', '.', ';', ':').TrimEnd();
        if (action.Length > 1 && char.IsUpper(action[0]) && char.IsLower(action[1]))
            action = $"{char.ToLowerInvariant(action[0])}{action[1..]}";

        return action;
    }

    /// <summary>The speech with its first letter capitalised, as speech is when it has no action before it.</summary>
    public static string Capitalize(string speech)
    {
        return speech.Length == 0 || !char.IsLower(speech[0])
            ? speech
            : $"{char.ToUpperInvariant(speech[0])}{speech[1..]}";
    }
}
