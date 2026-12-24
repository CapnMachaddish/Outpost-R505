using Content.Client._WG.Audio;
using Content.Shared._WG.Performance;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;

namespace Content.Client._WG.Performance;

/// <summary>Plays the light sounds the server sends, and predicts the local player's own.</summary>
public sealed partial class WGLightSoundSystem : SharedWGLightSoundSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WGGaspSoundSystem _gasps = default!;

    /// <summary>Reports the source when a sound from a server message plays.</summary>
    public event Action<NetEntity>? SoundPlayed;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGLightSoundEvent>(OnSound);
    }

    private void OnSound(WGLightSoundEvent ev)
    {
        // A source outside this client's view has no sound to hear. One that left it is kept, detached, and can't be played on.
        if (!TryGetEntity(ev.Source, out var source) || TerminatingOrDeleted(source)
            || (MetaData(source.Value).Flags & MetaDataFlags.Detached) != 0)
            return;

        // A local stream loads its file as it is made, so the gasp option has to be applied first.
        var sound = ev.Sound;
        var path = _audio.GetAudioPath(sound);
        if (_gasps.Choose(path) is not { } file)
            return;

        if (file != path)
            sound = new ResolvedPathSpecifier(file);

        _audio.PlayEntity(sound, Filter.Local(), source.Value, false, ev.Params);
        SoundPlayed?.Invoke(ev.Source);
    }

    public override void PlayPredicted(SoundSpecifier? sound, EntityUid source, EntityUid? user, AudioParams? audioParams = null)
    {
        _audio.PlayPredicted(sound, source, user, audioParams);
    }

    public override void PlayPvs(SoundSpecifier? sound, EntityUid source, AudioParams? audioParams = null)
    {
        _audio.PlayPvs(sound, source, audioParams);
    }

    public override bool AnyoneNear(EntityUid source) => true;
}
