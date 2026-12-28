using System.Numerics;
using Content.Shared._WG.ShipBody;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Client._WG.ShipBody;

/// <summary>The sounds of a gesture, each from the part that makes it. Few at once, and as loud as the player wants a ship's body.</summary>
public sealed partial class WGShipBodyPlayerSystem
{
    private static readonly SoundSpecifier KnockSound = new SoundCollectionSpecifier("MetalThud");

    /// <summary>The most sounds that start within half a second.</summary>
    private const int MostSounds = 4;

    /// <summary>A sound this late, in seconds, isn't played: whoever comes aboard later finds the mood, not its beginning.</summary>
    private const float TooLate = 1f;

    private const float HeardFrom = 12f;
    private const float ShoveRange = 10f;
    private const float ShoveStrength = 0.06f;

    private readonly List<double> _sounded = new();

    /// <summary>How many sounds this client has started. Tests read it.</summary>
    public int SoundsPlayed { get; private set; }

    private void PlayVoice(WGShipPlay play, WGGestureTrack track, int index)
    {
        if (track.Sound == null)
            return;

        var times = play.Gesture.KnockBack && play.Message.Beats is { } beats ? beats : track.At;
        while (play.Sounded[index] < times.Count && play.Age >= times[play.Sounded[index]])
        {
            var turn = play.Sounded[index];
            if (!play.Silent && play.Age - times[turn] < TooLate)
            {
                // The ship's parts may not be found yet, so it waits for them until it is too late.
                if (Source(play, track, turn) is not { } from)
                    return;

                Sound(track.Sound, from);
            }

            play.Sounded[index]++;
        }
    }

    /// <summary>In a room with nothing left to move, the hull is knocked on in the rhythm the lamps would have had.</summary>
    private void PlayHull(WGShipPlay play)
    {
        if (play.HullBeats is not { } beats || play.Message.Beats != null)
            return;

        while (play.HullSounded < beats.Count && play.Age >= beats[play.HullSounded])
        {
            var late = play.Age - beats[play.HullSounded++] >= TooLate;
            if (!play.Silent && !late && Source(play, null, 0) is { } from)
                Sound(KnockSound, from);
        }
    }

    /// <summary>Where a sound comes from, or null when everything that could make it is shushed.</summary>
    private EntityCoordinates? Source(WGShipPlay play, WGGestureTrack? track, int turn)
    {
        var from = track?.From ?? WGGesturePart.Voice;
        if (from == WGGesturePart.Target && TryGetEntity(play.Message.Target, out var target) && InView(target.Value))
            return Transform(target.Value).Coordinates;

        // All of a ship speaks from the lamp nearest to whoever listens.
        var whole = play.Gesture.Reach == WGGestureReach.Ship;
        if (whole && from == WGGesturePart.Voice)
            from = WGGesturePart.Lamps;

        if (from is WGGesturePart.Voice or WGGesturePart.Target)
            return new EntityCoordinates(play.Ship, About(play));

        var part = from switch
        {
            WGGesturePart.Lamps => Lead(play),
            WGGesturePart.Shiver => WGGesturePart.Leaves,
            _ => from,
        };
        if (part == WGGesturePart.Hull)
            return new EntityCoordinates(play.Ship, whole ? Listener(play.Ship) ?? play.Message.Place : play.Message.Place);

        Gather(play, part, from == WGGesturePart.Lamps);
        if (play.Message.Side != Vector2.Zero)
            _taking.RemoveAll(taker => Vector2.Dot(taker.Position - play.Message.Place, play.Message.Side) < 0f);

        if (_taking.Count > 0)
            return new EntityCoordinates(play.Ship, _taking[turn % _taking.Count].Position);

        return whole || _quiet.Count > 0 ? null : new EntityCoordinates(play.Ship, play.Message.Place);
    }

    /// <summary>Where this player looks from, in a ship's own coordinates, if they are on its map.</summary>
    private Vector2? Listener(EntityUid ship)
    {
        var eye = _eye.CurrentEye.Position;
        return Transform(ship).MapID == eye.MapId ? Vector2.Transform(eye.Position, _transform.GetInvWorldMatrix(ship)) : null;
    }

    private void Sound(SoundSpecifier sound, EntityCoordinates from)
    {
        _sounded.RemoveAll(time => _clock - time > 0.5);
        if (_volume <= 0f || _sounded.Count >= MostSounds)
            return;

        _sounded.Add(_clock);
        SoundsPlayed++;
        var how = sound.Params
            .AddVolume(SharedAudioSystem.GainToVolume(_volume))
            .WithVariation(0.05f)
            .WithMaxDistance(HeardFrom);
        _audio.PlayStatic(sound, Filter.Local(), from, false, how);
    }

    /// <summary>Gives the view of someone aboard and near a small shove, as strong as their screen shake is set.</summary>
    private void Shove(WGShipPlay play, WGGestureTrack track, int index)
    {
        if (play.Sounded[index] > 0)
            return;

        play.Sounded[index] = 1;
        if (play.Slow || play.Silent || track.Keys.Count < 2 || _player.LocalEntity is not { } local
            || Transform(local).GridUid != play.Ship || Listener(play.Ship) is not { } listener)
            return;

        var whole = play.Gesture.Reach == WGGestureReach.Ship;
        var way = whole ? -play.Message.Side : listener - play.Message.Place;
        if (way == Vector2.Zero || !whole && way.Length() > ShoveRange)
            return;

        _recoil.KickCamera(local, Vector2.Normalize(way) * track.Keys[1].Y * ShoveStrength);
    }
}
