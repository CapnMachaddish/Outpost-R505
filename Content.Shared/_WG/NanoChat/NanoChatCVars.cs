using Robust.Shared.Configuration;

namespace Content.Shared._WG.NanoChat;

/// <summary>ColoTalk settings.</summary>
[CVarDefs]
public sealed class NanoChatCVars
{
    /// <summary>How loud the alert for a new ColoTalk message is to the player who gets it; 0 plays nothing.</summary>
    public static readonly CVarDef<float> AlertVolume =
        CVarDef.Create("wg.nanochat.alert_volume", 0.5f, CVar.CLIENTONLY | CVar.ARCHIVE);
}
