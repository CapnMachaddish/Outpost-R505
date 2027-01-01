using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using Content.Shared.Ghost;
using Content.Shared.Humanoid;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Sprite;
using Content.Shared.Vehicle.Components;
using Robust.Shared.EntitySerialization;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Shards;

/// <summary>
/// People, animals, robots and what one rides in. A map is saved without them because their prototypes say so; a zone
/// takes them along, and puts back what no file carries.
/// </summary>
public sealed partial class WGShardSystem
{
    [Dependency] private BodyRigSystem _rigs = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedScaleVisualsSystem _scales = default!;

    /// <summary>Ticks to wait for the database to hand over a custom body.</summary>
    private const int RigTicks = 300;

    /// <summary>Custom bodies the database hasn't handed over yet.</summary>
    private readonly List<(EntityUid Uid, string Hash, Task<BodyRigData?> Reading)> _lateRigs = new();

    /// <summary>Whether something goes along although it says that it isn't saved with maps.</summary>
    private bool GoesAlong(EntityUid uid)
    {
        return (HasComp<MobStateComponent>(uid) || HasComp<VehicleComponent>(uid) || HasComp<MechComponent>(uid))
               && !HasComp<GhostComponent>(uid);
    }

    /// <summary>Collects everything that is saved with a zone, and the prototypes that would have kept it out.</summary>
    private void Include(EntitySerializer serializer, EntityUid uid, HashSet<EntityUid> things, HashSet<EntityPrototype> lifted)
    {
        if (!serializer.IsSerializable(uid))
        {
            if (MetaData(uid).EntityPrototype is not { MapSavable: false } proto || !GoesAlong(uid))
                return;

            lifted.Add(proto);
        }

        things.Add(uid);
        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            Include(serializer, child, things, lifted);
        }
    }

    /// <summary>
    /// Has the engine take prototypes along that it leaves out of maps. Never for longer than a call, as ships are saved
    /// between two ticks of a zone, and nobody is to be sold with one.
    /// </summary>
    private static void Lift(HashSet<EntityPrototype> lifted, bool on)
    {
        foreach (var proto in lifted)
        {
            proto.MapSavable = on;
        }
    }

    /// <summary>Whether something is in or on anything else that goes along, however deep.</summary>
    private bool IsCarried(EntityUid uid)
    {
        for (var at = Transform(uid).ParentUid; at.IsValid(); at = Transform(at).ParentUid)
        {
            if (GoesAlong(at))
                return true;
        }

        return false;
    }

    /// <summary>Notes on the bodies in a zone what would be lost on the way.</summary>
    private void Prepare(HashSet<EntityUid> things)
    {
        foreach (var uid in things)
        {
            // Whoever is in a vehicle or on somebody's shoulders is noted with them.
            if (GoesAlong(uid) && !IsCarried(uid))
                Note(uid);

            if (TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
                humanoid.WGKept = true;

            // Many things set the scale without telling the component, and only the component is saved.
            if (TryComp<ScaleVisualsComponent>(uid, out var scale)
                && _appearance.TryGetData<System.Numerics.Vector2>(uid, ScaleVisuals.Scale, out var shown)
                && shown != scale.Scale)
                _scales.SetSpriteScale(uid, shown);
        }
    }

    /// <summary>Gives the bodies in a zone back what no file carries, while time still stands still in it.</summary>
    private IEnumerable<NextTick> Mend(EntityUid map)
    {
        var scales = new List<Entity<ScaleVisualsComponent>>();
        var scaled = AllEntityQuery<ScaleVisualsComponent, TransformComponent>();
        while (scaled.MoveNext(out var uid, out var comp, out var xform))
        {
            if (xform.MapUid == map)
                scales.Add((uid, comp));
        }

        foreach (var (uid, comp) in scales)
        {
            _appearance.SetData(uid, ScaleVisuals.Scale, comp.Scale, EnsureComp<AppearanceComponent>(uid));
        }

        yield return default;

        // An empty mech is no body, and has notes all the same.
        var noted = new List<Entity<WGShardNotesComponent>>();
        var notes = AllEntityQuery<WGShardNotesComponent, TransformComponent>();
        while (notes.MoveNext(out var uid, out var comp, out var xform))
        {
            if (xform.MapUid == map)
                noted.Add((uid, comp));
        }

        foreach (var ent in noted)
        {
            if (!TerminatingOrDeleted(ent))
                Recall(ent);
            if (Spent)
                yield return default;
        }

        var bodies = new List<EntityUid>();
        var mobs = AllEntityQuery<MobStateComponent, TransformComponent>();
        while (mobs.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == map)
                bodies.Add(uid);
        }

        foreach (var uid in bodies)
        {
            if (TerminatingOrDeleted(uid))
                continue;

            Refresh(uid);
            foreach (var wait in FitRig(uid))
            {
                yield return wait;
            }

            var ev = new WGShardBodyLoadedEvent();
            RaiseLocalEvent(uid, ref ev);
            if (Spent)
                yield return default;
        }
    }

    /// <summary>Fits a body to its custom body again. Its shape is in the database and not in the file.</summary>
    private IEnumerable<NextTick> FitRig(EntityUid uid)
    {
        if (CompOrNull<HumanoidAppearanceComponent>(uid)?.BodyRig is not { } hash)
            yield break;

        var reading = _rigs.TryGetBody(hash, () => !TerminatingOrDeleted(uid));
        for (var tick = 0; !reading.IsCompleted && tick < RigTicks; tick++)
        {
            yield return default;
        }

        // The zone doesn't wait for ever, but the body still gets it.
        if (!reading.IsCompleted)
        {
            Log.Warning($"The custom body of {ToPrettyString(uid)} takes long to come from the database, so it has its species' limbs until then.");
            _lateRigs.Add((uid, hash, reading));
            yield break;
        }

        Refit(uid, hash, reading);
        yield return default;
    }

    private void Refit(EntityUid uid, string hash, Task<BodyRigData?> reading)
    {
        // By the time it is read, something may have given them another shape.
        if (TerminatingOrDeleted(uid) || CompOrNull<HumanoidAppearanceComponent>(uid)?.BodyRig != hash)
            return;

        if (reading.IsCompletedSuccessfully && reading.GetAwaiter().GetResult() is { } rig)
            _rigs.WGRefit(uid, hash, rig);
        else
            Log.Error($"Could not get the custom body of {ToPrettyString(uid)}, so it has its species' limbs for now.");
    }

    /// <summary>Fits the bodies whose zones were awake before the database had answered.</summary>
    private void RefitLate()
    {
        for (var i = _lateRigs.Count - 1; i >= 0; i--)
        {
            var (uid, hash, reading) = _lateRigs[i];
            if (!reading.IsCompleted)
                continue;

            _lateRigs.RemoveAt(i);
            Refit(uid, hash, reading);
        }
    }
}