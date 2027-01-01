using Content.Shared.Chat.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceVulpkanin;

/// <summary>A nose good enough to read food, drink and bodies by. The other nose abilities need it too.</summary>
[RegisterComponent, Access(typeof(WGNoseSystem))]
public sealed partial class WGNoseComponent : Component
{
    [DataField]
    public TimeSpan SniffDelay = TimeSpan.FromSeconds(1.5);

    /// <summary>How long a harsh smell takes the nose away for.</summary>
    [DataField]
    public TimeSpan NumbFor = TimeSpan.FromMinutes(1);

    [DataField]
    public SoundSpecifier SniffSound = new SoundCollectionSpecifier("WGNoseSniff",
        AudioParams.Default.WithVolume(-6f).WithMaxDistance(5f));

    [DataField]
    public ProtoId<EmotePrototype> Sneeze = "Sneeze";

    [ViewVariables]
    public TimeSpan NumbUntil;
}
