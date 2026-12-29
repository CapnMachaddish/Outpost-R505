using Content.Shared._WG.NanoChat;
using Robust.Client.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Player;

namespace Content.Client._WG.NanoChat;

/// <summary>Plays the alert for a new ColoTalk message, as loud as this player set it.</summary>
public sealed partial class NanoChatAlertSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private AudioSystem _audio = default!;

    private static readonly SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");

    /// <summary>How much louder than the file a full slider plays, in decibels, so half is about the file's own level.</summary>
    private const float Boost = 6f;

    /// <summary>The volume the last alert played at, in decibels; null until one plays. For tests.</summary>
    public float? LastVolume { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<NanoChatAlertEvent>(OnAlert);
    }

    private void OnAlert(NanoChatAlertEvent ev)
    {
        var gain = _cfg.GetCVar(NanoChatCVars.AlertVolume);
        if (gain <= 0f)
            return;

        LastVolume = SharedAudioSystem.GainToVolume(gain) + Boost;
        _audio.PlayGlobal(Sound, Filter.Local(), false, AudioParams.Default.WithVolume(LastVolume.Value));
    }
}
