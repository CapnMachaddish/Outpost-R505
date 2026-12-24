using Content.Shared._Mono.Radio;

namespace Content.Server._Mono.Radio;

public sealed partial class HeadsetPunishmentSystem
{
    /// <summary>Whether a headset would punish its wearer for this message. Nobody is punished here.</summary>
    public bool WgIsPunished(string message)
    {
        foreach (var id in _activePrototypes)
        {
            if (!_prototypes.TryIndex<HeadsetPunishmentPrototype>(id, out var config))
                continue;

            foreach (var word in config.Words)
            {
                if (CountMatches(message, word) > 0)
                    return true;
            }
        }

        return false;
    }
}