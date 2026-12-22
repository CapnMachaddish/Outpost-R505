using Robust.Shared.Serialization;

namespace Content.Shared._WG.Audio.InternetSound;

/// <summary>
/// Names a song on its way to a client, with a link to it, or an empty one when its site isn't on the server's list
/// (#396). The client shows it once the player hears the song. Not sent for stealth plays.
/// </summary>
[Serializable, NetSerializable]
public sealed class InternetSoundLinkEvent(int id, string title, string url) : EntityEventArgs
{
    public readonly int Id = id;
    public readonly string Title = title;
    public readonly string Url = url;
}
