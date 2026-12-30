using Content.Shared.Traits.Assorted;
using Robust.Shared.Audio;

namespace Content.Client.Traits;

public sealed partial class ParacusiaSystem
{
    /// <summary>The sounds an incident draws from, for a roll from 0 to 1.</summary>
    public static SoundSpecifier PickSound(ParacusiaComponent paracusia, float roll)
    {
        return paracusia.RareSounds != null && roll < paracusia.RareChance ? paracusia.RareSounds : paracusia.Sounds;
    }
}
