using Content.Shared._WG.CodaSites;
using Content.Shared._WG.CodaSong;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.CodaSites;

/// <summary>What the sites sing: each has a singer at its middle, whose singers turn when something goes wrong there.</summary>
public sealed partial class WGCodaSiteSystem
{
    private const string SingerProto = "WGCodaSiteSinger";

    /// <summary>How much a site's singers turn in a second, and how much they come back.</summary>
    private const float SongTurnRate = 0.5f;
    private const float SongSettleRate = 0.05f;

    private TimeSpan _nextSong;

    /// <summary>Gives a placed site its voice: a singer at the middle of its grid, heard a way past its hull.</summary>
    private void PrepareSong(EntityUid grid, WGCodaSitePrototype site)
    {
        if (site.Song == null || !TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        var box = gridComp.LocalAABB;
        var singer = SpawnAttachedTo(SingerProto, new EntityCoordinates(grid, box.Center));
        var source = EnsureComp<WGSongSourceComponent>(singer);
        source.Source = site.Song;
        source.Range = box.Size.Length() / 2f + site.SongReach;
        source.Turned = site.SongTurned;
        Dirty(singer, source);
        EnsureComp<WGCodaSiteSingerComponent>(singer).Rest = site.SongTurned;
    }

    /// <summary>The singer of the site on a grid, if it has one.</summary>
    public EntityUid? SingerOn(EntityUid? grid)
    {
        if (grid == null)
            return null;

        var singers = EntityQueryEnumerator<WGCodaSiteSingerComponent, TransformComponent>();
        while (singers.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                return uid;
        }

        return null;
    }

    /// <summary>
    /// Turns a site's singers this far, for this long or until <see cref="ReleaseSong"/>. A further hold is kept, and
    /// only a hold as far as it can make it last longer.
    /// </summary>
    public void TurnSong(EntityUid? grid, float turned, TimeSpan? duration = null)
    {
        if (SingerOn(grid) is not { } uid || !TryComp<WGCodaSiteSingerComponent>(uid, out var singer))
            return;

        // Never below how they stand at rest.
        turned = Math.Clamp(MathF.Max(turned, singer.Rest), 0f, 1f);
        var until = duration == null ? (TimeSpan?) null : _timing.CurTime + duration.Value;
        if (singer.Held is not { } held)
        {
            singer.Held = turned;
            singer.Until = until;
            return;
        }

        if (turned < held)
            return;

        singer.Held = turned;
        // No end outlasts any end.
        if (singer.Until != null && (until == null || until > singer.Until))
            singer.Until = until;
    }

    /// <summary>Lets a site's singers settle back to how they stand at rest.</summary>
    public void ReleaseSong(EntityUid? grid)
    {
        if (SingerOn(grid) is not { } uid || !TryComp<WGCodaSiteSingerComponent>(uid, out var singer))
            return;

        singer.Held = null;
        singer.Until = null;
    }

    private void UpdateSongs(TimeSpan now)
    {
        if (now < _nextSong)
            return;

        const float step = 0.5f;
        _nextSong = now + TimeSpan.FromSeconds(step);
        var singers = EntityQueryEnumerator<WGCodaSiteSingerComponent, WGSongSourceComponent>();
        while (singers.MoveNext(out var uid, out var singer, out var source))
        {
            if (singer.Held != null && singer.Until is { } until && now >= until)
            {
                singer.Held = null;
                singer.Until = null;
            }

            var target = singer.Held ?? singer.Rest;
            if (MathF.Abs(source.Turned - target) < 0.001f)
                continue;

            source.Turned = target > source.Turned
                ? MathF.Min(target, source.Turned + SongTurnRate * step)
                : MathF.Max(target, source.Turned - SongSettleRate * step);
            Dirty(uid, source);
        }
    }
}
