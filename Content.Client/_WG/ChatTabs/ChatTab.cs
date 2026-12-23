using System.Linq;
using System.Text;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Shared.Chat;

namespace Content.Client._WG.ChatTabs;

/// <summary>
/// One chat tab: a name and the channels it shows.
/// </summary>
public sealed class ChatTab
{
    public const int MaxTabs = 10;
    public const int MaxNameLength = 16;

    /// <summary>
    /// Every channel, including ones added later. Saved as <c>*</c>.
    /// </summary>
    public const ChatChannel AllChannels = (ChatChannel) uint.MaxValue;

    /// <summary>
    /// What the default All tab shows: every channel but OOC. Saved as <c>*,-OOC,-DiscordOOC</c>.
    /// </summary>
    public const ChatChannel DefaultAllChannels = AllChannels & ~(ChatChannel.OOC | ChatChannel.DiscordOOC);

    private const char TabSeparator = '|';
    private const char NameSeparator = '=';
    private const char ChannelSeparator = ',';
    private const char ExcludePrefix = '-';
    private const string AllChannelsToken = "*";
    private const char RadioPrefix = '~';

    public string Name;
    public ChatChannel Channels;

    /// <summary>
    /// The radio channels the tab shows while it shows radio, by prototype id; null for every one, including ones added
    /// later. Saved after the channels as <c>~</c> and a <c>~id</c> for each.
    /// </summary>
    public HashSet<string>? Radio;

    public ChatTab(string name, ChatChannel channels, HashSet<string>? radio = null)
    {
        Name = name;
        Channels = channels;
        Radio = radio;
    }

    /// <summary>
    /// Whether the tab shows lines on a channel. A radio line that doesn't say which channel it came over is on every
    /// tab with radio.
    /// </summary>
    public bool Shows(ChatChannel channel, string? radio)
    {
        return (Channels & channel) != 0
            && (channel != ChatChannel.Radio || Radio == null || radio == null || Radio.Contains(radio));
    }

    /// <summary>
    /// The channels a chat box can show at all.
    /// </summary>
    public static ChatChannel KnownChannels
    {
        get
        {
            ChatChannel known = 0;
            foreach (var channel in ChannelFilterPopup.WgChannels)
            {
                known |= channel;
            }

            return known;
        }
    }

    /// <summary>
    /// Strips the save format's separators and control characters, and trims to <see cref="MaxNameLength"/>.
    /// </summary>
    public static string SanitizeName(string name)
    {
        var builder = new StringBuilder(MaxNameLength);
        foreach (var c in name.Trim())
        {
            if (c == TabSeparator || c == NameSeparator || char.IsControl(c))
                continue;

            builder.Append(c);
            if (builder.Length >= MaxNameLength)
                break;
        }

        return builder.ToString().Trim();
    }

    /// <summary>
    /// Reads tabs saved by <see cref="Format"/>, skipping entries it can't read.
    /// </summary>
    public static List<ChatTab> Parse(string value)
    {
        var tabs = new List<ChatTab>();
        foreach (var entry in value.Split(TabSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var split = entry.IndexOf(NameSeparator);
            if (split <= 0)
                continue;

            var name = SanitizeName(entry[..split]);
            if (name.Length == 0)
                continue;

            var channels = entry[(split + 1)..];
            tabs.Add(new ChatTab(name, ParseChannels(channels), ParseRadio(channels)));
            if (tabs.Count >= MaxTabs)
                break;
        }

        return tabs;
    }

    public static string Format(IEnumerable<ChatTab> tabs)
    {
        return string.Join(TabSeparator, tabs.Select(tab => $"{tab.Name}{NameSeparator}{FormatChannels(tab.Channels)}{FormatRadio(tab.Radio)}"));
    }

    private static HashSet<string>? ParseRadio(string value)
    {
        HashSet<string>? radio = null;
        foreach (var entry in value.Split(ChannelSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var id = entry.Trim();
            if (id.Length == 0 || id[0] != RadioPrefix)
                continue;

            radio ??= new HashSet<string>();
            if (id.Length > 1)
                radio.Add(id[1..]);
        }

        return radio;
    }

    private static string FormatRadio(HashSet<string>? radio)
    {
        if (radio == null)
            return string.Empty;

        var saved = new StringBuilder();
        saved.Append(ChannelSeparator).Append(RadioPrefix);
        foreach (var id in radio.OrderBy(id => id, StringComparer.Ordinal))
        {
            saved.Append(ChannelSeparator).Append(RadioPrefix).Append(id);
        }

        return saved.ToString();
    }

    private static ChatChannel ParseChannels(string value)
    {
        ChatChannel channels = 0;
        foreach (var entry in value.Split(ChannelSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var name = entry.Trim();
            if (name == AllChannelsToken)
            {
                channels = AllChannels;
                continue;
            }

            // After *, a channel with a minus is left out.
            var exclude = name.Length > 1 && name[0] == ExcludePrefix;
            if (exclude)
                name = name[1..];

            foreach (var channel in ChannelFilterPopup.WgChannels)
            {
                if (channel.ToString() != name)
                    continue;

                if (exclude)
                    channels &= ~channel;
                else
                    channels |= channel;
            }
        }

        return channels;
    }

    private static string FormatChannels(ChatChannel channels)
    {
        // Every channel but a few is saved as * less those, so it still shows channels added later.
        if ((channels | KnownChannels) == AllChannels)
        {
            var saved = new StringBuilder(AllChannelsToken);
            foreach (var channel in ChannelFilterPopup.WgChannels)
            {
                if ((channels & channel) == 0)
                    saved.Append(ChannelSeparator).Append(ExcludePrefix).Append(channel.ToString());
            }

            return saved.ToString();
        }

        return string.Join(ChannelSeparator, ChannelFilterPopup.WgChannels.Where(c => (channels & c) != 0));
    }
}
