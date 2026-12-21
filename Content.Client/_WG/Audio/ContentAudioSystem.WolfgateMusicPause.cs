using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;

namespace Content.Client.Audio;

/// <summary>What is holding the music paused; it resumes once none are left.</summary>
[Flags]
public enum WgMusicPauseReason : byte
{
    None = 0,
    InternetSound = 1 << 0,
    SoundtrackMute = 1 << 1,
    CombatMusicPreview = 1 << 2,
    CodaSong = 1 << 3,
    Avatar = 1 << 4,
}

/// <summary>
/// Lets internet sounds, the soundtrack mute and combat music previews pause ambient, combat and lobby music, then resume it.
/// A partial so the music systems stay untouched.
/// </summary>
public sealed partial class ContentAudioSystem
{
    private readonly HashSet<EntityUid> _wgPausedMusic = new();
    private WgMusicPauseReason _wgMusicPauseReasons;

    /// <summary>The volume each track faded out for the Coda's song had before, to come back to.</summary>
    private readonly Dictionary<EntityUid, float> _wgFadedFrom = new();

    /// <summary>
    /// Pauses current music and keeps any new track paused until every reason is resumed.
    /// </summary>
    public void PauseMusicWolfgate(WgMusicPauseReason reason)
    {
        _wgMusicPauseReasons |= reason;
        EnforceMusicPauseWolfgate();
    }

    /// <summary>Other music holds, including an explicit mute, take precedence over the Avatar.</summary>
    public bool WgAvatarSilenced => (_wgMusicPauseReasons & ~WgMusicPauseReason.Avatar) != 0;

    /// <summary>Whether something other than the Coda's song is holding music paused, such as an internet sound or the
    /// soundtrack mute; the song falls silent with it.</summary>
    public bool WgMusicHeldElsewhere => (_wgMusicPauseReasons & ~WgMusicPauseReason.CodaSong) != 0;

    /// <summary>
    /// Whether the Coda's song has the listener, fading in or between pieces; a Lattice band's own piece waits for it.
    /// </summary>
    public bool WgCodaSongHolding { get; set; }

    /// <summary>Whether combat music is playing now; the Coda's song blends with it rather than holding it off.</summary>
    public bool WgCombatMusicPlaying => _isCombatMusicPlaying && _currentlyPlaying == MusicType.Combat;

    /// <summary>Fades out whatever music is playing now, combat included, and stops it, unless it is paused before the fade ends.</summary>
    public void FadeOutMusicWolfgate(float seconds)
    {
        if (_ambientMusicStream is not { } stream || _fadingOut.ContainsKey(stream) || !TryComp<AudioComponent>(stream, out var audio))
            return;

        // Paused partway down, it is held, and comes back at the volume it had (or was fading up to).
        _wgFadedFrom[stream] = _fadingIn.TryGetValue(stream, out var rising) ? rising.Item2 : audio.Volume;
        FadeOut(stream, audio, seconds);
    }

    /// <summary>Drops a pause reason like <see cref="ResumeMusicWolfgate"/>, fading the music back in rather than
    /// starting it at full volume.</summary>
    public void ResumeMusicFadingWolfgate(WgMusicPauseReason reason, float seconds)
    {
        var resuming = new List<EntityUid>(_wgPausedMusic);
        ResumeMusicWolfgate(reason);
        if (_wgMusicPauseReasons != WgMusicPauseReason.None)
            return;

        foreach (var uid in resuming)
        {
            if (TryComp<AudioComponent>(uid, out var audio) && audio.State == AudioState.Playing && !_fadingIn.ContainsKey(uid))
                FadeIn(uid, audio, seconds);
        }
    }

    /// <summary>
    /// Pauses tracks the music loops started since the last call. Run every frame while paused.
    /// </summary>
    public void EnforceMusicPauseWolfgate()
    {
        if (_wgMusicPauseReasons == WgMusicPauseReason.None)
            return;

        PauseMusicStream(_ambientMusicStream);
        PauseMusicStream(_lobbySoundtrackInfo?.MusicStreamEntityUid);
    }

    /// <summary>
    /// Drops a pause reason and, once none are left, resumes every track that still exists.
    /// </summary>
    public void ResumeMusicWolfgate(WgMusicPauseReason reason)
    {
        _wgMusicPauseReasons &= ~reason;
        if (_wgMusicPauseReasons != WgMusicPauseReason.None)
            return;

        foreach (var uid in _wgPausedMusic)
        {
            if (!TryComp<AudioComponent>(uid, out var audio) || audio.State != AudioState.Paused)
                continue;

            if (_wgFadedFrom.TryGetValue(uid, out var volume))
                _audio.SetVolume(uid, volume, audio);
            _audio.SetState(uid, AudioState.Playing, component: audio);
        }

        _wgPausedMusic.Clear();
        _wgFadedFrom.Clear();
    }

    private void PauseMusicStream(EntityUid? uid)
    {
        if (uid == null || !TryComp<AudioComponent>(uid, out var audio))
            return;

        // The engine starts a new track on its first audio frame even if we paused it before then,
        // leaving it marked paused but audible. Combat and biome changes hit this, so re-pause those too.
        var restarted = audio.State == AudioState.Paused && audio.Playing;
        if (audio.State != AudioState.Playing && !restarted)
            return;

        _audio.SetState(uid, AudioState.Paused, force: restarted, component: audio);
        _wgPausedMusic.Add(uid.Value);
        // Held partway through its fade to the Coda's song: the fade stops here, or it would run on and end the track.
        if (_wgFadedFrom.ContainsKey(uid.Value))
            _fadingOut.Remove(uid.Value);
    }
}
