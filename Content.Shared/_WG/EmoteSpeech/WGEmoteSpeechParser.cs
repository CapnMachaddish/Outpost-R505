using System.Text;

namespace Content.Shared._WG.EmoteSpeech;

/// <summary>One part of an emote: narration, or words in quotes that are spoken aloud, and where it starts in the emote.</summary>
public readonly record struct WGEmoteSegment(string Text, bool Spoken, int Start = 0);

/// <summary>
/// Splits an emote into narration and the words quoted in it: <c>leans in. "Over here." She waves.</c> has a spoken
/// "Over here." between two pieces of narration. Straight and curly quotes both work; a quote left open runs to the end.
/// </summary>
public static class WGEmoteSpeechParser
{
    /// <summary>The most segments an emote is split into; anything after stays narration.</summary>
    public const int MaxSegments = 16;

    public static List<WGEmoteSegment> Split(string emote)
    {
        var segments = new List<WGEmoteSegment>();
        var current = new StringBuilder();
        var spoken = false;
        var start = 0;

        for (var i = 0; i < emote.Length; i++)
        {
            var c = emote[i];
            var opens = !spoken && c is '"' or '“';
            var closes = spoken && c is '"' or '”';
            if (segments.Count < MaxSegments - 1 && (opens || closes))
            {
                Flush(segments, current, spoken, start);
                spoken = !spoken;
                continue;
            }

            if (current.Length == 0)
                start = i;

            current.Append(c);
        }

        Flush(segments, current, spoken, start);
        return segments;
    }

    /// <summary>Whether the emote has any words to speak.</summary>
    public static bool HasSpeech(List<WGEmoteSegment> segments)
    {
        foreach (var segment in segments)
        {
            if (segment.Spoken && !string.IsNullOrWhiteSpace(segment.Text))
                return true;
        }

        return false;
    }

    private static void Flush(List<WGEmoteSegment> segments, StringBuilder current, bool spoken, int start)
    {
        if (current.Length == 0)
            return;

        segments.Add(new WGEmoteSegment(current.ToString(), spoken, start));
        current.Clear();
    }
}
