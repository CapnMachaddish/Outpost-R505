using System.Linq;
using Content.Shared._WG.ChatTabs;
using Content.Shared.Chat;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatTabs;

// Automated radio speakers the player has muted. The lines stay in the history, so an unmuted speaker's come back.
public sealed partial class ChatTabsUIController
{
    /// <summary>The most speakers a player can mute.</summary>
    public const int MaxMutedSpeakers = 50;

    private readonly List<string> _muted = new();

    /// <summary>The names of the muted speakers, in the order they were muted.</summary>
    public IReadOnlyList<string> MutedSpeakers => _muted;

    /// <summary><see cref="MutedSpeakers"/> changed.</summary>
    public event Action? MutedChanged;

    private void InitializeMuted()
    {
        foreach (var name in _cfg.GetCVar(WGChatTabsCVars.MutedSpeakers).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (_muted.Count < MaxMutedSpeakers && !_muted.Contains(name))
                _muted.Add(name);
        }
    }

    /// <summary>Whether a line is from a muted speaker. Only a line the server marks as automated can be.</summary>
    public bool IsMuted(ChatMessage msg)
    {
        return IsMuted(msg.WgAnnouncer);
    }

    /// <summary>Whether an automated speaker is muted; never for a line that names none.</summary>
    public bool IsMuted(string? announcer)
    {
        return announcer != null && _muted.Contains(announcer);
    }

    /// <summary>Hides an automated speaker's radio lines on every tab.</summary>
    public void Mute(string name)
    {
        if (name.Length == 0 || name.Contains('\n') || _muted.Count >= MaxMutedSpeakers || _muted.Contains(name))
            return;

        _muted.Add(name);

        // Their lines are hidden on every tab now, so none is unread.
        foreach (var unseen in _unseen.Keys.Where(key => key.Announcer == name).ToList())
        {
            _unseen.Remove(unseen);
        }

        // Read in the history too, so unmuting doesn't bring them back as unread in the filter popup alone.
        foreach (var (_, msg) in _chat.History)
        {
            if (msg.WgAnnouncer == name)
                msg.Read = true;
        }

        SaveMuted();
    }

    public void Unmute(string name)
    {
        if (_muted.Remove(name))
            SaveMuted();
    }

    /// <summary>Puts a mute button at the end of an automated speaker's line.</summary>
    public void AddMuteLink(ChatMessage msg)
    {
        // A line played back from a replay has the button already. The space tells it from the same text in a name, where
        // the bracket is escaped.
        if (msg.WgAnnouncer is not { Length: > 0 } name || msg.WrappedMessage.Contains($" [{WGMuteSpeakerTag.TagName}="))
            return;

        msg.WrappedMessage = $"{msg.WrappedMessage} [{WGMuteSpeakerTag.TagName}=\"{FormattedMessage.EscapeStringParameter(name)}\"/]";
    }

    private void SaveMuted()
    {
        _cfg.SetCVar(WGChatTabsCVars.MutedSpeakers, string.Join('\n', _muted));
        _cfg.SaveToFile();
        MutedChanged?.Invoke();
        OnFilterChanged();
    }
}
