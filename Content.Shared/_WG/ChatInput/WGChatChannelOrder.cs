using Content.Shared.Chat;

namespace Content.Shared._WG.ChatInput;

/// <summary>
/// One row of a channel list: a chat channel, or with <paramref name="Radio"/> a radio channel under Radio.
/// <paramref name="Column"/> is where the selector popup puts it, and <paramref name="StartsGroup"/> asks for a gap
/// above it.
/// </summary>
public readonly record struct WGChannelEntry(ChatSelectChannel Channel, string? Radio, int Column, bool StartsGroup);

/// <summary>
/// The one order every channel list uses: the selector popup's columns and the composer's list. In-character talk,
/// then the out-of-character group next to you, then the wider channels; Radio and its channels stand beside them.
/// </summary>
public static class WGChatChannelOrder
{
    /// <summary>The most rows a radio column holds before the rest start another, so the popup fits on screen.</summary>
    public const int MaxRadioRows = 12;

    /// <summary>The first column's groups, top to bottom.</summary>
    public static readonly ChatSelectChannel[][] Groups =
    {
        new[] { ChatSelectChannel.Local, ChatSelectChannel.Whisper, ChatSelectChannel.Emotes, ChatSelectChannel.Subtle },
        new[] { ChatSelectChannel.LOOC, ChatSelectChannel.SubtleOOC },
        new[] { ChatSelectChannel.OOC, ChatSelectChannel.Dead, ChatSelectChannel.Admin, ChatSelectChannel.Event, ChatSelectChannel.Mentor },
    };

    /// <summary>The channels of the radio columns, after Radio's own: they reach people far away, as it does.</summary>
    public static readonly ChatSelectChannel[] BesideRadio = { ChatSelectChannel.CollectiveMind };

    /// <summary>
    /// The rows to list, in order, for someone who can use <paramref name="available"/> and the radio channels in
    /// <paramref name="radioChannels"/>, which keep the order they are given in. Radio's channels are only listed
    /// with Radio itself.
    /// </summary>
    public static List<WGChannelEntry> Build(ChatSelectChannel available, IEnumerable<string> radioChannels, int maxRadioRows = MaxRadioRows)
    {
        var entries = new List<WGChannelEntry>();
        var first = true;
        foreach (var group in Groups)
        {
            var startsGroup = !first;
            foreach (var channel in group)
            {
                if ((available & channel) == 0)
                    continue;

                entries.Add(new WGChannelEntry(channel, null, 0, startsGroup));
                startsGroup = false;
                first = false;
            }
        }

        var column = 1;
        var rows = 0;
        void Add(ChatSelectChannel channel, string? radio, bool startsGroup)
        {
            if (rows >= Math.Max(1, maxRadioRows))
            {
                column++;
                rows = 0;
            }

            entries.Add(new WGChannelEntry(channel, radio, column, startsGroup && rows > 0));
            rows++;
        }

        if ((available & ChatSelectChannel.Radio) != 0)
        {
            Add(ChatSelectChannel.Radio, null, false);
            foreach (var radio in radioChannels)
            {
                Add(ChatSelectChannel.Radio, radio, false);
            }
        }

        foreach (var channel in BesideRadio)
        {
            if ((available & channel) != 0)
                Add(channel, null, true);
        }

        return entries;
    }
}
