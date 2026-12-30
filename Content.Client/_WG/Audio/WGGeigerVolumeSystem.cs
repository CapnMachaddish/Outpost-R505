using Content.Shared._WG.CCVar;
using Robust.Client.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;

namespace Content.Client._WG.Audio;

/// <summary>Scales Geiger counter clicks by the player's volume setting.</summary>
public sealed partial class WGGeigerVolumeSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>The server starts the clicks and doesn't say what for, so they are known by their files.</summary>
    private const string Clicks = "/Audio/Items/Geiger/";

    private float _volume = 1f;

    public override void Initialize()
    {
        base.Initialize();

        // The engine resets each stream's gain on the frames it processes audio.
        UpdatesAfter.Add(typeof(AudioSystem));

        Subs.CVar(_cfg, GeigerCVars.Volume, value => _volume = value, true);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_volume >= 1f)
            return;

        var query = EntityQueryEnumerator<AudioComponent>();
        while (query.MoveNext(out var audio))
        {
            var file = audio.FileName;
            if (file.StartsWith(Clicks, StringComparison.Ordinal))
                audio.Gain = SharedAudioSystem.VolumeToGain(audio.Params.Volume) * _volume;
        }
    }
}
