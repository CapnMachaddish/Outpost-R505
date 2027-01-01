using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Threading.Tasks;
using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.BodyRig;

// The frames of bodies. Drawing one out takes several times as long as the screen has to be drawn again, so a thread does it
// for all bodies, one frame after another, and only what is done is loaded here. Which goes first is settled anew each time
// the screen is drawn: what the player's own body shows now, then what others do, one animation of one body after another so
// that somebody walks soon however many there are, and then what may be shown later. What nobody wants any more isn't made.
// With more than fits, frames made ahead give way to those that are shown, and never to others made ahead; a body whose
// frames find no place stands still.
public sealed partial class BodyRigSystem
{
    [Dependency] private IPlayerManager _players = default!;

    /// <summary>
    /// How long a frame is kept for whoever wanted it, in seconds. With more of them wanted than fit, some bodies go
    /// without walking, as all of them would be made over and over otherwise.
    /// </summary>
    private const float PoseRest = 2;

    /// <summary>The most frames that are being made or wait to be loaded, enough to keep the thread busy until the screen is drawn again.</summary>
    private const int MostOrdered = 6;

    /// <summary>How many sheets a frame is taken to need before one of the body's was made.</summary>
    private const int LikelySheets = 8;

    /// <summary>How much a frame matters: the player's own body shows it, or a doll; somebody else's does; or one of them may later.</summary>
    private const int OwnNow = 0;

    private const int OthersNow = 1;
    private const int OwnLater = 2;
    private const int OthersLater = 3;
    private const int Unforeseen = 4;

    /// <summary>The most bytes of frames kept over all bodies; the least recently wanted goes first.</summary>
    private long _mostPoseBytes = 128 * 1024 * 1024;

    /// <summary>The most bytes of frames kept for one body, past which its own go first, so that it can't push out others'.</summary>
    private long _mostPoseShare = 64 * 1024 * 1024;

    /// <summary>About the most time that loading frames takes each time the screen is drawn, in milliseconds.</summary>
    private double _loadTime = 3;

    private readonly HashSet<BodyRigPosed> _baked = new();

    private long _poseBytes;

    /// <summary>The frames that are shown now but aren't whole, by how much they matter, how far off their body is and when they were asked for.</summary>
    private readonly Dictionary<BodyRigPosed, (int Rank, float Distance, int Order)> _asked = new();

    /// <summary>Those that are being made or are done.</summary>
    private readonly List<FrameJob> _ordered = new();

    private readonly List<FrameWish> _wishes = new();

    private FrameWorker _worker = new();

    private readonly Stopwatch _loading = new();

    /// <summary>Whose frames are asked for now.</summary>
    private (int Rank, float Distance) _asker;

    /// <summary>How often the screen was drawn.</summary>
    private long _drawn;

    /// <summary>Whether another thread makes them.</summary>
    private bool _aside;

    /// <summary>Whether one was made at once since the screen was last drawn.</summary>
    private bool _madeAtOnce;

    /// <summary>A frame somebody wants.</summary>
    /// <param name="Left">How many of its animation aren't made yet.</param>
    private readonly record struct FrameWish(BodyRigPosed Posed, int Rank, int Left, float Distance, int Order);

    /// <summary>A garment to draw out on a frame, and what is known of its art.</summary>
    private readonly record struct Garment(Warp Warp, StateArt? Art, BodyRigSwatch? Swatch);

    /// <summary>A frame to draw out, with all that takes, as nothing else may be looked at on another thread; and what it came to.</summary>
    private sealed class FrameJob
    {
        public BodyRigPosed Posed = default!;
        public BodyRigDrawn Drawn;
        public BodyRigHuman Human = default!;
        public Dictionary<string, BodyRigPrint> Standing = default!;
        public List<Garment> Garments = new();

        /// <summary>About how much it will take up.</summary>
        public long Likely;

        public Exception? Error;

        public BodyRigArt? Body;
        public BodyRigArt? Maps;

        /// <summary>States of either that are the standing body's.</summary>
        public readonly List<string> SharedBody = new();

        public readonly List<string> SharedMaps = new();

        public readonly BodyRigCloth Cloth = new();
        public long ClothBytes;

        /// <summary>The garments, each as a picture or as a map.</summary>
        public readonly List<(Garment Garment, bool Picture, BodyRigArt Art)> Drawings = new();
    }

    /// <summary>Draws out frames on another thread, one at a time.</summary>
    private sealed class FrameWorker
    {
        private readonly List<FrameJob> _todo = new();
        private readonly Queue<FrameJob> _done = new();
        private bool _runs;

        /// <summary>Has frames made after those it has.</summary>
        public void Give(List<FrameJob> jobs)
        {
            lock (_todo)
            {
                _todo.AddRange(jobs);
                if (_runs || _todo.Count == 0)
                    return;

                _runs = true;
            }

            Task.Run(Run);
        }

        /// <summary>The frames it hasn't begun, which it won't make now.</summary>
        public List<FrameJob> TakeBack()
        {
            lock (_todo)
            {
                var left = new List<FrameJob>(_todo);
                _todo.Clear();
                return left;
            }
        }

        public bool TryTake([NotNullWhen(true)] out FrameJob? done)
        {
            lock (_todo)
            {
                return _done.TryDequeue(out done);
            }
        }

        private void Run()
        {
            while (true)
            {
                FrameJob job;
                lock (_todo)
                {
                    if (_todo.Count == 0)
                    {
                        _runs = false;
                        return;
                    }

                    job = _todo[0];
                    _todo.RemoveAt(0);
                }

                DrawOut(job);
                lock (_todo)
                {
                    _done.Enqueue(job);
                }
            }
        }
    }

    private void InitializeFrames()
    {
        Subs.CVar(_cfg, BodyRigCVars.FramesAhead, ahead => _aside = ahead, true);
    }

    private void ShutdownFrames()
    {
        // What it is at is finished, and nobody takes it.
        _worker.TakeBack();
        _worker = new FrameWorker();
        _ordered.Clear();
        _asked.Clear();
        _wishes.Clear();
    }

    /// <summary>Whether a frame has all that is worn on its body.</summary>
    private static bool IsWhole(BodyRigPosed posed)
    {
        return posed.Body != null && (posed.Variant.Worn & ~posed.Drawn) == 0;
    }

    /// <summary>Whether a frame is here to be shown. If not, or if something is missing on it, it is made.</summary>
    /// <param name="alone">Whether it is shown by itself, and not only once others are here too.</param>
    private bool BakePose(BodyRigVariant variant, BodyRigPosed posed, bool alone = true)
    {
        posed.Wanted = _timing.RealTime;
        if (!IsWhole(posed) && !posed.Failed)
        {
            // A body that is made in the studio is shown at once, as its player draws on it.
            if (alone && !_madeAtOnce && !variant.Evicted && posed.Job == null && !BodyRigRules.IsValidHash(variant.Key) && TryOrder(posed, OwnNow) is { } job)
            {
                _madeAtOnce = true;
                DrawOut(job);
                Load(job);
            }
            else
            {
                _asked.TryAdd(posed, (_asker.Rank, _asker.Distance, _asked.Count));
            }
        }

        posed.Here |= IsWhole(posed);
        return posed.Body != null && (posed.Here || posed.Failed);
    }

    /// <summary>How much the frames of a humanoid matter, and how far off it is.</summary>
    private (int Rank, float Distance) AskerOf(EntityUid uid)
    {
        if (uid == _players.LocalEntity || IsClientSide(uid))
            return (OwnNow, 0);

        return (OthersNow, Vector2.DistanceSquared(_transform.GetWorldPosition(uid), _eye.CurrentEye.Position.Position));
    }

    /// <summary>Sees what is worn on each body in sight, which its frames need maps for.</summary>
    private void SeeWhatIsWorn()
    {
        foreach (var worn in _worn.Values)
        {
            worn.Variant.Worn = BodyRigDrawn.Body;
        }

        foreach (var (uid, worn) in _worn)
        {
            if (worn.Variant.Poses.Count == 0 || !IsInSight(uid) || !TryComp<SpriteComponent>(uid, out var sprite))
                continue;

            foreach (var (key, warp) in worn.Warped)
            {
                // What was taken off is still listed until the body moves.
                if (warp.Slot >= 0 && _sprite.LayerMapTryGet((uid, sprite), key, out _, false))
                    worn.Variant.Worn |= BodyRigBaker.SlotOf(warp.Slot);
            }

            if (Burns((uid, sprite), worn))
                worn.Variant.Worn |= BodyRigDrawn.Fire;
        }
    }

    /// <summary>
    /// The frames a body in sight never goes without once they are made: those of what it shows, of the pose it is in and all that is on
    /// the way out of it, and of the walks that go with that.
    /// </summary>
    private static IEnumerable<BodyRigPosed> Kept(Worn worn)
    {
        if (worn.Posed is not { } shown)
            yield break;

        var pose = shown.Trigger switch
        {
            BodyRigTrigger.Pose => shown.Number,
            BodyRigTrigger.Walk => BodyRigData.PoseOf(shown.Number),
            _ => NoPose,
        };

        foreach (var posed in worn.Variant.Poses)
        {
            if (posed.Trigger == shown.Trigger && posed.Number == shown.Number
                || posed.Trigger == BodyRigTrigger.Pose && IsOnTheWayOut(worn.Variant.Nodes, pose, posed.Number)
                || posed.Trigger == BodyRigTrigger.Walk && BodyRigData.PoseOf(posed.Number) == pose)
            {
                yield return posed;
            }
        }
    }

    /// <summary>Whether a pose is another one, or one that is struck from it or further on.</summary>
    private static bool IsOnTheWayOut(List<BodyRigNode> poses, int pose, int other)
    {
        for (var steps = 0; pose >= 0 && pose < poses.Count && steps < poses.Count; steps++)
        {
            if (pose == other)
                return true;

            pose = poses[pose].From;
        }

        return false;
    }

    /// <summary>Has the frames made that are wanted most, and lets go of those that nobody wants any more.</summary>
    private void OrderFrames()
    {
        _drawn++;
        foreach (var job in _worker.TakeBack())
        {
            _ordered.Remove(job);
            if (job.Posed.Job == job)
                job.Posed.Job = null;
        }

        Wish();
        var jobs = new List<FrameJob>();
        // Bodies one frame of which found no room, so that not every frame of each is tried.
        var full = new HashSet<BodyRigVariant>();
        foreach (var wish in _wishes)
        {
            if (_ordered.Count >= MostOrdered || full.Count >= MostOrdered)
                break;

            if (full.Contains(wish.Posed.Variant))
                continue;

            if (TryOrder(wish.Posed, wish.Rank) is { } job)
                jobs.Add(job);
            else if (wish.Posed.Job == null)
                full.Add(wish.Posed.Variant);
        }

        _wishes.Clear();
        _asked.Clear();
        _madeAtOnce = false;
        if (_aside)
        {
            _worker.Give(jobs);
            return;
        }

        foreach (var job in jobs)
        {
            DrawOut(job);
            Load(job);
        }
    }

    /// <summary>Lists the frames that aren't whole, those that matter most first.</summary>
    private void Wish()
    {
        var left = new Dictionary<(BodyRigVariant, BodyRigTrigger, int), int>();
        foreach (var (posed, (rank, distance, order)) in _asked)
        {
            if (IsWanting(posed))
                _wishes.Add(new FrameWish(posed, rank, Left(posed), distance, order));
        }

        foreach (var (uid, worn) in _worn)
        {
            if (worn.Variant.Poses.Count == 0 || worn.Variant.Evicted || TerminatingOrDeleted(uid) || !IsInSight(uid))
                continue;

            foreach (var posed in Kept(worn))
            {
                posed.Wanted = _timing.RealTime;
            }

            if (!_aside || !_animate || _shown.ContainsKey(uid) || IsClientSide(uid))
                continue;

            var (rank, distance) = AskerOf(uid);
            rank = rank == OwnNow ? OwnLater : OthersLater;
            var order = 0;
            foreach (var posed in Ahead(uid, worn))
            {
                order++;
                // Several may wear the same body.
                if (posed.Foreseen == _drawn && posed.Rank <= rank)
                    continue;

                (posed.Foreseen, posed.Rank, posed.Order) = (_drawn, rank, order);
                if (IsWanting(posed) && !_asked.ContainsKey(posed))
                    _wishes.Add(new FrameWish(posed, rank, rank == OwnLater ? 0 : Left(posed), distance, order));
            }
        }

        // One animation of one body after another: those with the least left to make first.
        _wishes.Sort((a, b) =>
        {
            var by = a.Rank.CompareTo(b.Rank);
            by = by != 0 ? by : a.Left.CompareTo(b.Left);
            by = by != 0 ? by : a.Distance.CompareTo(b.Distance);
            return by != 0 ? by : a.Order.CompareTo(b.Order);
        });

        int Left(BodyRigPosed posed)
        {
            var key = (posed.Variant, posed.Trigger, posed.Number);
            if (!left.TryGetValue(key, out var count))
            {
                foreach (var other in posed.Variant.Poses)
                {
                    if (other.Trigger == posed.Trigger && other.Number == posed.Number && !IsWhole(other))
                        count++;
                }

                left[key] = count;
            }

            return count;
        }

        static bool IsWanting(BodyRigPosed posed) => !posed.Failed && !posed.Variant.Evicted && posed.Job == null && !IsWhole(posed);
    }

    /// <summary>What it takes to make a frame, or null when there is no room for it.</summary>
    private FrameJob? TryOrder(BodyRigPosed posed, int rank)
    {
        // The same frame may have been wished for twice.
        if (posed.Job != null || GetHuman() is not { } human)
            return null;

        var variant = posed.Variant;
        var likely = variant.FrameBytes > 0 ? variant.FrameBytes : (long) LikelySheets * BodyRigRules.SheetBytes(variant.Canvas);
        if (!MakeRoom(variant, likely, rank))
            return null;

        var job = new FrameJob
        {
            Posed = posed,
            Drawn = variant.Worn & ~posed.Drawn,
            Human = human,
            Standing = variant.Prints,
            Garments = GarmentsOn(variant),
            Likely = likely,
        };

        posed.Job = job;
        _ordered.Add(job);
        return job;
    }

    /// <summary>The garments worn on a body that are drawn out for each of its frames.</summary>
    private List<Garment> GarmentsOn(BodyRigVariant variant)
    {
        var garments = new List<Garment>();
        foreach (var (uid, worn) in _worn)
        {
            if (worn.Variant != variant || !IsInSight(uid))
                continue;

            foreach (var warp in worn.Warped.Values)
            {
                if ((warp.Garment ?? warp.Cloth) == null || garments.Count >= MaxCloth || garments.Exists(known => known.Warp == warp))
                    continue;

                garments.Add(new Garment(warp, warp.Garment is { } garment ? GarmentArt(garment) : null, warp.Cloth is { } cloth ? SwatchOf(cloth) : null));
            }
        }

        return garments;
    }

    /// <summary>Whether a frame fits with those there are, once all that matter less have made place.</summary>
    private bool MakeRoom(BodyRigVariant variant, long bytes, int rank)
    {
        long ordered = 0, own = 0;
        foreach (var job in _ordered)
        {
            ordered += job.Likely;
            if (job.Posed.Variant == variant)
                own += job.Likely;
        }

        // One that wants more at once than its share goes without, and the others don't.
        while (variant.PoseBytes + own + bytes > _mostPoseShare)
        {
            if (!DropLeast(rank, variant))
                return false;
        }

        while (_poseBytes + ordered + bytes > _mostPoseBytes)
        {
            if (!DropLeast(rank))
                return false;
        }

        return true;
    }

    /// <summary>Lets go of the frame that is missed least. False when none matters less than what wants its place.</summary>
    /// <param name="rank">How much that matters.</param>
    /// <param name="of">The body it has to be of, or any for null.</param>
    private bool DropLeast(int rank, BodyRigVariant? of = null)
    {
        BodyRigPosed? least = null;
        var worth = rank;
        foreach (var posed in _baked)
        {
            if (of != null && posed.Variant != of || (_timing.RealTime - posed.Wanted).TotalSeconds < PoseRest)
                continue;

            // Those that would be made last go first, and of those nobody will want the one that wasn't for longest.
            var its = posed.Foreseen == _drawn ? posed.Rank : Unforeseen;
            if (its < worth || its == rank
                || its == worth && (its == Unforeseen ? posed.Wanted >= least!.Wanted : posed.Order <= least!.Order))
            {
                continue;
            }

            // Somebody out of sight still shows it.
            if (IsShown(posed))
                continue;

            (least, worth) = (posed, its);
        }

        if (least == null)
            return false;

        DropPose(least);
        return true;
    }

    private bool IsShown(BodyRigPosed posed)
    {
        foreach (var worn in _worn.Values)
        {
            if (worn.Posed == posed)
                return true;
        }

        return false;
    }

    /// <summary>Lets go of a frame's art; it is made again when it is needed.</summary>
    private void DropPose(BodyRigPosed posed)
    {
        if (_baked.Remove(posed))
        {
            _poseBytes -= posed.Bytes;
            posed.Variant.PoseBytes -= posed.Bytes;
        }

        Forget(posed.Body);
        DropCloth(posed.Cloth);
        posed.Body = null;
        posed.Maps = null;
        posed.Bytes = 0;
        posed.Drawn = BodyRigDrawn.None;
        posed.Here = false;
        posed.Job = null;
    }

    /// <summary>Draws out a frame. Runs on any thread: it only reads what never changes, and writes to nothing but the job.</summary>
    private static void DrawOut(FrameJob job)
    {
        try
        {
            var posed = job.Posed;
            var variant = posed.Variant;
            var baked = BodyRigBaker.Bake(variant.Rig, job.Human, variant.Present, posed.Frame, variant.Baked, job.Drawn);
            if ((job.Drawn & BodyRigDrawn.Body) != 0)
            {
                TakeOutLoops(baked, posed);
                job.Body = Pack(baked.Canvas, BodyStates(baked), true, job.Standing, job.SharedBody);
            }

            var maps = new List<BodyRigState>();
            if ((job.Drawn & BodyRigDrawn.Fire) != 0)
                maps.Add(new BodyRigState(BodyRigVariant.FireState, new[] { baked.Fire }));

            for (var s = 0; s < baked.Maps.Length; s++)
            {
                if (!job.Drawn.HasSlot(s))
                    continue;

                // Garments are drawn out where some of their cloth is from another side or is wrapped around parts, but for those
                // too short to be.
                if (baked.Sides[s] == null && baked.Tones[s] == null)
                    maps.Add(new BodyRigState(BodyRigRules.WarpedSlots[s], new[] { baked.Maps[s] }));

                if (baked.Sides[s] == null && baked.ShortMaps[s] is { } shortMap)
                    maps.Add(new BodyRigState(BodyRigVariant.ShortState(s), new[] { shortMap }));
            }

            job.Maps = Pack(baked.Canvas, maps, false, job.Standing, job.SharedMaps);
            job.ClothBytes = KeepCloth(job.Cloth, baked);
            foreach (var garment in job.Garments)
            {
                DrawGarment(job, garment, baked.Canvas);
            }
        }
        catch (Exception e)
        {
            job.Error = e;
        }
    }

    /// <summary>Draws out a garment as the frame has it, as <see cref="PictureOf"/> or <see cref="ClothMap"/> would once it is shown.</summary>
    private static void DrawGarment(FrameJob job, Garment garment, int canvas)
    {
        var warp = garment.Warp;
        var picture = job.Cloth.Sides[warp.Slot] != null && warp.Garment != null;
        Drawing? drawing = null;
        if (picture && garment.Art is { } art)
            drawing = Painted(job.Cloth, warp.Slot, warp.State == BodyRigVariant.ShortState(warp.Slot), art, garment.Swatch, canvas);
        else if (!picture && warp.Cloth != null && garment.Swatch is { } swatch && job.Cloth.Slots[warp.Slot] is { } sheets)
            drawing = Laid(sheets, warp.Slot, swatch, canvas);

        if (drawing != null)
            job.Drawings.Add((garment, picture, drawing.Pack(canvas)));
    }

    /// <summary>Clears what a frame has of looping parts in the facings that show the standing body's instead (<see cref="StepOf(Worn, int)"/>).</summary>
    private static void TakeOutLoops(BodyRigBaked baked, BodyRigPosed posed)
    {
        var standing = posed.Variant.Baked;
        foreach (var slice in baked.Slices)
        {
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                var looped = slice.Owner[f];
                if (looped < 0 || posed.Changes[looped])
                    continue;

                var move = posed.Moves[standing.Looped[looped].Root][f];
                if (!Array.TrueForAll(standing.Reach[looped], step => BodyRigLoops.Fits(step[f], move, baked.Canvas)))
                    continue;

                for (var y = 0; y < baked.Canvas; y++)
                {
                    Array.Clear(slice.Sheets[0], BodyRigRules.PixelIndex(baked.Canvas, f, 0, y), baked.Canvas * 4);
                }
            }
        }
    }

    /// <summary>States as a file, without those that are the standing body's; null when that leaves none.</summary>
    /// <param name="shared">Gets the names of those.</param>
    private static BodyRigArt? Pack(int canvas, List<BodyRigState> states, bool srgb, Dictionary<string, BodyRigPrint> standing, List<string> shared)
    {
        states.RemoveAll(state =>
        {
            if (!standing.TryGetValue(state.Name, out var print) || print != BodyRigArt.PrintOf(state.Frames[0], canvas))
                return false;

            shared.Add(state.Name);
            return true;
        });

        return states.Count > 0 ? new BodyRigArt(canvas, states, srgb) : null;
    }

    /// <summary>Loads the frames that are done, as many as there is time for.</summary>
    private void LoadFrames()
    {
        _loading.Restart();
        for (var loaded = 1; _worker.TryTake(out var job); loaded++)
        {
            Load(job);
            var spent = _loading.Elapsed.TotalMilliseconds;
            if (spent + spent / loaded > _loadTime)
                break;
        }
    }

    /// <summary>Loads what was drawn out of a frame, unless it was let go of meanwhile. One that can't be made isn't tried again.</summary>
    private void Load(FrameJob job)
    {
        _ordered.Remove(job);
        var posed = job.Posed;
        if (posed.Job != job)
            return;

        posed.Job = null;
        try
        {
            if (job.Error is { } error)
                throw error;

            Take(job, posed, posed.Variant);
        }
        catch (Exception e)
        {
            Fail(posed.Variant.Key, "Making a frame", e);
            posed.Failed = true;
        }
    }

    private void Take(FrameJob job, BodyRigPosed posed, BodyRigVariant variant)
    {
        var what = $"Frame {posed.Index} of custom body {variant.Key}";
        var bytes = job.ClothBytes;
        var canvas = new Vector2i(variant.Canvas, variant.Canvas);
        if (posed.Body == null)
        {
            var body = job.Body == null ? new RSI(canvas, BodyRigResources.PathFor($"{posed.Name}-body")) : LoadRsi($"{posed.Name}-body", what, job.Body);
            if (body == null)
            {
                posed.Failed = true;
                return;
            }

            Share(variant.Body, job.SharedBody, body);
            bytes += job.Body?.Bytes ?? 0;
            posed.Body = body;
            posed.Maps = new RSI(canvas, BodyRigResources.PathFor($"{posed.Name}-maps"));
        }

        Share(variant.Maps, job.SharedMaps, posed.Maps!);
        if (job.Maps is { } drawn)
        {
            if (LoadRsi($"{posed.Name}-maps", what, drawn) is { } maps)
            {
                // Nothing is clicked by a map.
                Forget(maps);
                Share(maps, drawn.Corners.Keys, posed.Maps!);
                bytes += drawn.Bytes;
            }
            else
            {
                posed.Failed = true;
            }
        }

        posed.Cloth.Add(job.Cloth);
        foreach (var (garment, picture, art) in job.Drawings)
        {
            var warp = garment.Warp;
            var (rsi, state) = (picture ? warp.Garment : warp.Cloth)!.Value;
            if (picture)
                Add(posed.Cloth.Pictures, (warp.Slot, rsi, state, warp.State == BodyRigVariant.ShortState(warp.Slot)), art);
            else
                Add(posed.Cloth.Made, (warp.Slot, rsi, state), art);
        }

        posed.Drawn |= job.Drawn;
        posed.Bytes += bytes;
        _poseBytes += bytes;
        variant.PoseBytes += bytes;
        variant.FrameBytes = posed.Bytes;
        _baked.Add(posed);
        foreach (var (uid, worn) in _worn)
        {
            if (worn.Posed == posed && TryComp<SpriteComponent>(uid, out var sprite))
                ShowMaps((uid, sprite), worn);
        }

        void Add<TKey>(Dictionary<TKey, (RSI? Art, long Bytes)> known, TKey key, BodyRigArt art) where TKey : notnull
        {
            if (known.Count >= MaxCloth || known.ContainsKey(key))
                return;

            known[key] = (LoadRsi($"garment{++_madeCount}", $"A garment on custom body {variant.Key}", art), art.Bytes);
            bytes += art.Bytes;
        }
    }

    /// <summary>Has an RSI show states of another as its own.</summary>
    private static void Share(RSI from, IEnumerable<string> states, RSI to)
    {
        foreach (var name in states)
        {
            if (from.TryGetState(name, out var state))
                to.AddState(state);
        }
    }
}
