using System.Linq;
using System.Numerics;
using Content.Server._WG.Liquids;
using Content.Server.Actions;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.RaceFeroxi;
using Content.Shared._WG.Stealth;
using Content.Shared.Localizations;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceFeroxi.BloodTaste;

/// <summary>
/// Remembers where blood got into the sea for a short while, and tells a shark that tastes the water about the freshest
/// of it: a direction and a rough distance and age. It is about blood and never about whose it is.
/// </summary>
public sealed partial class WGBloodTasteSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;
    [Dependency] private WGFeroxiBodySystem _body = default!;

    /// <summary>How long blood can be tasted for.</summary>
    public static readonly TimeSpan Lasts = TimeSpan.FromSeconds(30);

    private const int MaxTraces = 256;

    /// <summary>How close to a body its blood gets into the water, in tiles.</summary>
    private const float Beside = 1.2f;

    /// <summary>Closer than this the blood is all around, and has no direction.</summary>
    private const float AllAround = 2f;

    private readonly Dictionary<(EntityUid Grid, Vector2i Tile), Trace> _traces = new();
    private readonly HashSet<Entity<MobStateComponent>> _near = new();
    private int _tasters;

    /// <summary>The last blood on one tile, and the bodies that were right there when it got in.</summary>
    private readonly record struct Trace(Vector2 Position, TimeSpan At, EntityUid[] Beside);

    /// <summary>What a shark tastes: where the blood is from it, how far in tiles, and how old.</summary>
    public readonly record struct Taste(Vector2 Offset, float Distance, TimeSpan Age);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSeaBloodEvent>(OnBlood);
        SubscribeLocalEvent<WGBloodTasterComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGBloodTasterComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGBloodTasterComponent, WGLiquidContactEvent>(OnContact);
        SubscribeLocalEvent<WGBloodTasterComponent, WGTasteWaterActionEvent>(OnAction);
    }

    private void OnStartup(Entity<WGBloodTasterComponent> ent, ref ComponentStartup args)
    {
        _tasters++;
    }

    private void OnShutdown(Entity<WGBloodTasterComponent> ent, ref ComponentShutdown args)
    {
        if (--_tasters <= 0)
            _traces.Clear();

        _body.ShowAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action, false);
    }

    /// <summary>The action is only there while it is of use.</summary>
    private void OnContact(Entity<WGBloodTasterComponent> ent, ref WGLiquidContactEvent args)
    {
        _body.ShowAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action, _body.InSea(ent));
    }

    private void OnBlood(ref WGSeaBloodEvent args)
    {
        if (_tasters <= 0)
            return;

        // Blood beside a hidden body may be its own, so it leaves no trace.
        if (IsHiddenBeside(args.Grid, args.Position))
            return;

        var key = (args.Grid, args.Position.Floored());
        if (_traces.Count >= MaxTraces && !_traces.ContainsKey(key))
        {
            Forget();
            if (_traces.Count >= MaxTraces)
                return;
        }

        _traces[key] = new Trace(args.Position, _timing.CurTime, _near.Select(mob => mob.Owner).ToArray());
    }

    /// <summary>Whether a hidden body is right beside a place now. Leaves every body there in <see cref="_near"/>.</summary>
    private bool IsHiddenBeside(EntityUid grid, Vector2 position)
    {
        _near.Clear();
        _lookup.GetEntitiesInRange(new EntityCoordinates(grid, position), Beside, _near, LookupFlags.Uncontained);
        return _near.Any(mob => _cloaks.IsCloaked(mob));
    }

    /// <summary>Whether someone who may have bled there has hidden since, wherever they are, or anyone hides there now.</summary>
    private bool IsHidden(EntityUid grid, Trace trace)
    {
        return trace.Beside.Any(mob => !TerminatingOrDeleted(mob) && _cloaks.IsCloaked(mob)) || IsHiddenBeside(grid, trace.Position);
    }

    private void Forget()
    {
        var oldest = _timing.CurTime - Lasts;
        foreach (var (key, trace) in _traces.ToArray())
        {
            if (trace.At < oldest || TerminatingOrDeleted(key.Grid))
                _traces.Remove(key);
        }
    }

    // The action is left unhandled: a handled one would clear the wait set in here.
    private void OnAction(Entity<WGBloodTasterComponent> ent, ref WGTasteWaterActionEvent args)
    {
        TryTaste(ent);
    }

    /// <summary>Tastes the water and tells the shark what is in it, or why it can't.</summary>
    public bool TryTaste(Entity<WGBloodTasterComponent> ent)
    {
        if (Refusal(ent) is { } refusal)
        {
            _body.Tell(ent, refusal);
            return false;
        }

        ent.Comp.ReadyAt = _timing.CurTime + ent.Comp.Wait;
        _actions.SetCooldown(ent.Comp.ActionEntity, ent.Comp.Wait);
        _popup.PopupEntity(Find(ent) is { } taste ? Describe(ent, taste) : Loc.GetString("wg-blood-taste-none"), ent, ent, PopupType.Medium);
        return true;
    }

    private LocId? Refusal(Entity<WGBloodTasterComponent> ent)
    {
        if (_body.MouthRefusal(ent) is { } refusal)
            return refusal;

        if (!_body.InSea(ent))
            return "wg-blood-taste-no-sea";

        if (_timing.CurTime < ent.Comp.ReadyAt)
            return "wg-blood-taste-too-soon";

        return null;
    }

    /// <summary>The freshest blood in reach on the shark's own level, leaving out what got in right beside it.</summary>
    public Taste? Find(Entity<WGBloodTasterComponent> ent)
    {
        Forget();
        var xform = Transform(ent);
        Taste? found = null;
        foreach (var (key, trace) in _traces)
        {
            if (key.Grid != xform.ParentUid || trace.Beside.Contains(ent.Owner))
                continue;

            var offset = trace.Position - xform.LocalPosition;
            var distance = offset.Length();
            var age = _timing.CurTime - trace.At;
            if (distance <= ent.Comp.Range && (found is not { } best || age < best.Age) && !IsHidden(key.Grid, trace))
                found = new Taste(offset, distance, age);
        }

        return found;
    }

    /// <summary>The words for a taste. They are all the player gets.</summary>
    public string Describe(EntityUid shark, Taste taste)
    {
        var age = Loc.GetString(taste.Age < Lasts / 3 ? "wg-blood-taste-fresh" : taste.Age < Lasts * 2 / 3 ? "wg-blood-taste-thin" : "wg-blood-taste-old");
        if (taste.Distance < AllAround)
            return Loc.GetString("wg-blood-taste-here", ("age", age));

        var distance = Loc.GetString(taste.Distance < 7f ? "wg-blood-taste-close" : taste.Distance < 14f ? "wg-blood-taste-off" : "wg-blood-taste-far");
        var world = _transform.GetWorldRotation(Transform(shark).ParentUid).RotateVec(taste.Offset);
        return Loc.GetString("wg-blood-taste-found",
            ("age", age),
            ("distance", distance),
            ("direction", ContentLocalizationManager.FormatDirection(world.GetDir()).ToLowerInvariant()));
    }
}
