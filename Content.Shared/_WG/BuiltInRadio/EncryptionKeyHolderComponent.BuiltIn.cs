using Robust.Shared.Prototypes;

namespace Content.Shared.Radio.Components;

public sealed partial class EncryptionKeyHolderComponent
{
    /// <summary>Channels this radio always has, with or without keys.</summary>
    [DataField, AutoNetworkedField]
    public HashSet<ProtoId<RadioChannelPrototype>> WgBuiltInChannels = new();
}
