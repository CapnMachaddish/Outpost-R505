using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;

namespace Content.Client.Audio;

/// <summary>
/// What a hymn needs from the music: to fade it out, hold it paused, and fade it back in. The hymn fades the track
/// itself, outside the music system's fade lists, so a track change during a hymn never meets a half-faded stream.
/// </summary>
public sealed partial class ContentAudioSystem
{
    /// <summary>What silences a hymn as well as the music.</summary>
    private const WgMusicPauseReason WgHymnSilencers =
        WgMusicPauseReason.InternetSound | WgMusicPauseReason.SoundtrackMute | WgMusicPauseReason.CombatMusicPreview;

    private bool _wgHymnHolding;
    private readonly HashSet<EntityUid> _wgHymnPaused = new();

    /// <summary>The stream a hymn faded, its volume before the fade, and how fast it falls per second.</summary>
    private (EntityUid Stream, float Volume, float Rate)? _wgHymnFaded;

    /// <summary>Whether combat music is playing now; a hymn gives way to it.</summary>
    public bool WgHymnCombatPlaying => _isCombatMusicPlaying && _currentlyPlaying == MusicType.Combat;

    /// <summary>Whether something that silences music holds it now.</summary>
    public bool WgHymnSilenced => (_wgMusicPauseReasons & WgHymnSilencers) != 0;

    /// <summary>Starts fading out the music playing now. <see cref="WgHymnUpdate"/> carries the fade on.</summary>
    public void WgHymnFadeOutMusic(float seconds)
    {
        if (_ambientMusicStream is not { } stream || TerminatingOrDeleted(stream) || _fadingOut.ContainsKey(stream)
            || seconds <= 0f || !TryComp<AudioComponent>(stream, out var audio))
            return;

        // A fade-in still running would leave the volume short of the track's own.
        var volume = _fadingIn.Remove(stream, out var fadeIn) ? fadeIn.TargetVolume : audio.Volume;
        _wgHymnFaded = (stream, volume, (audio.Volume - MinVolume) / seconds);
    }

    /// <summary>Carries the hymn's fade on. Run every frame.</summary>
    public void WgHymnUpdate(float frameTime)
    {
        if (_wgHymnFaded is not { } faded || _wgHymnPaused.Contains(faded.Stream))
            return;

        // Replaced, or being faded by the music system: no longer the hymn's to fade.
        if (faded.Stream != _ambientMusicStream || _fadingOut.ContainsKey(faded.Stream)
            || !TryComp<AudioComponent>(faded.Stream, out var audio))
        {
            _wgHymnFaded = null;
            return;
        }

        _audio.SetVolume(faded.Stream, MathF.Max(MinVolume, audio.Volume - faded.Rate * frameTime), audio);
    }

    /// <summary>Holds the music paused for a hymn, and keeps any new track paused until it lets go.</summary>
    public void WgHymnHoldMusic()
    {
        _wgHymnHolding = true;
        WgHymnEnforceHold();
    }

    /// <summary>Pauses tracks the music loops started since the last call. Run every frame while the hymn holds.</summary>
    public void WgHymnEnforceHold()
    {
        if (!_wgHymnHolding)
            return;

        if (!WgHymnCombatPlaying)
            WgHymnPause(_ambientMusicStream);
        WgHymnPause(_lobbySoundtrackInfo?.MusicStreamEntityUid);
    }

    /// <summary>
    /// Lets the music go: what the hymn held fades back in, or stays paused under any reason that still holds it.
    /// </summary>
    public void WgHymnReleaseMusic(float seconds)
    {
        _wgHymnHolding = false;
        var faded = _wgHymnFaded;
        _wgHymnFaded = null;

        // A fade the hold never reached turns round where it stands.
        if (faded is { } early && !_wgHymnPaused.Contains(early.Stream))
            WgHymnRaise(early.Stream, early.Volume, seconds);

        foreach (var uid in _wgHymnPaused)
        {
            if (!TryComp<AudioComponent>(uid, out var audio) || audio.State != AudioState.Paused)
                continue;

            // Replaced while held: the music system is fading it out, or nothing owns it any more.
            if (_fadingOut.ContainsKey(uid))
                continue;

            if (uid != _ambientMusicStream && uid != _lobbySoundtrackInfo?.MusicStreamEntityUid)
            {
                _audio.Stop(uid, audio);
                continue;
            }

            var held = faded is { } f && f.Stream == uid ? f.Volume : (float?) null;
            if (_wgMusicPauseReasons != WgMusicPauseReason.None)
            {
                if (held is { } restore)
                    _audio.SetVolume(uid, restore, audio);
                _wgPausedMusic.Add(uid);
                continue;
            }

            _audio.SetState(uid, AudioState.Playing, component: audio);
            if (held is { } target)
                WgHymnRaise(uid, target, seconds);
            else if (!_fadingIn.ContainsKey(uid))
                FadeIn(uid, audio, seconds);
        }

        _wgHymnPaused.Clear();
    }

    /// <summary>Fades a stream up from where it is to a volume.</summary>
    private void WgHymnRaise(EntityUid stream, float target, float seconds)
    {
        if (!TryComp<AudioComponent>(stream, out var audio))
            return;

        if (seconds <= 0f || audio.Volume >= target)
        {
            _audio.SetVolume(stream, target, audio);
            return;
        }

        // UpdateFades raises the volume by -change per second up to the target.
        _fadingIn[stream] = ((audio.Volume - target) / seconds, target);
    }

    private void WgHymnPause(EntityUid? uid)
    {
        if (uid == null || !TryComp<AudioComponent>(uid, out var audio))
            return;

        // The engine starts a new track on its first audio frame even if it was paused before then.
        var restarted = audio.State == AudioState.Paused && audio.Playing;
        if (audio.State != AudioState.Playing && !restarted)
        {
            // Claim a track another reason paused, so lifting that reason doesn't resume it while the hymn holds.
            if (audio.State == AudioState.Paused && _wgPausedMusic.Remove(uid.Value))
                _wgHymnPaused.Add(uid.Value);
            return;
        }

        _audio.SetState(uid, AudioState.Paused, force: restarted, component: audio);
        _wgHymnPaused.Add(uid.Value);
    }
}
