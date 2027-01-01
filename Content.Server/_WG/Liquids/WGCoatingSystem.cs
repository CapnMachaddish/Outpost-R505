using System.Numerics;
using Content.Server.Destructible;
using Content.Server._WG.GroundCover;
using Content.Server._WG.Warmth;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Clothing.Components;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory.Events;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Vehicles.Hardpoint;
using Content.Shared._WG.Warmth;
using Content.Shared._WG.Wolfmed.Wounds;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Liquids;

/// <summary>Tracks surface stains and the limited contact time of corrosive splashes.</summary>
public sealed partial class WGCoatingSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private WGWarmthSystem _warmth = default!;
    [Dependency] private WGLiquidSystem _water = default!;
    [Dependency] private WGSeaSpillSystem _sea = default!;
    [Dependency] private WGBasinSystem _pools = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGGroundCoverSystem _weather = default!;

    private TimeSpan _next;
    private readonly HashSet<EntityUid> _active = new();
    private readonly List<EntityUid> _exposed = new();
    private const int DryWashBudget = 64;
    private readonly LinkedList<EntityUid> _dryBlood = new();
    private readonly Dictionary<EntityUid, LinkedListNode<EntityUid>> _dryNodes = new();
    internal int ActiveCount => _active.Count;
    internal int DryCount => _dryBlood.Count;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSurfaceTouchEvent>(OnTouch);
        SubscribeLocalEvent<MobStateComponent, WGLiquidContactEvent>(OnImmersion);
        SubscribeLocalEvent<WGEtchedClothComponent, ExaminedEvent>((uid, comp, args) =>
        {
            if (args.IsInDetailsRange)
                args.PushMarkup(Loc.GetString("wg-coating-etched"));
        });
        SubscribeLocalEvent<WolfmedPartDamageEvent>(OnPartDamage);
        SubscribeLocalEvent<WGCoatingComponent, ComponentStartup>(OnCoatingStartup);
        SubscribeLocalEvent<WGCoatingComponent, EntParentChangedMessage>((Entity<WGCoatingComponent> ent, ref EntParentChangedMessage ev) =>
        {
            if (ent.Comp.Visible.Coverage > 0)
                _active.Add(ent);
        });
        SubscribeLocalEvent<WGCoatingComponent, ExaminedEvent>(OnExamine);
        SubscribeLocalEvent<WGCoatingComponent, ComponentShutdown>((Entity<WGCoatingComponent> ent, ref ComponentShutdown ev) =>
        {
            _active.Remove(ent.Owner);
            ForgetDry(ent.Owner);
        });
        SubscribeLocalEvent<DidEquipEvent>(OnEquip);
        SubscribeLocalEvent<DidUnequipEvent>(OnUnequip);
        InitializeCleaning();
        InitializeSpit();
        InitializeResidue();
        InitializeContact();
    }

    /// <summary>Exposed bodies, items and solid fixtures can carry a persistent mark.</summary>
    public bool CanCoat(EntityUid uid) => HasComp<MobStateComponent>(uid) || Chassis(uid) ||
        HasComp<HardpointIntegrityComponent>(uid) || HasComp<ClothingComponent>(uid) ||
        HasComp<ItemComponent>(uid) || HasComp<DamageableComponent>(uid) && (Transform(uid).Anchored || HasComp<DestructibleComponent>(uid));

    /// <summary>Bias splatter towards the incoming side of a solid surface.</summary>
    public void Face(EntityUid uid, Vector2 normal)
    {
        if (TryComp<WGAcidFilmComponent>(uid, out var film))
            film.Mark = film.Mark with { Face = normal };
        else if (TryComp<WGCoatingComponent>(uid, out var coat) && coat.Own.Coverage > 0)
            coat.Own = coat.Own with { Face = normal };
        else
            return;
        Refresh(uid);
    }

    private EntityUid Surface(EntityUid uid)
    {
        if (HasComp<InventoryComponent>(uid) &&
            (_inventory.TryGetSlotEntity(uid, "outerClothing", out var item) ||
             _inventory.TryGetSlotEntity(uid, "jumpsuit", out item)))
            return item.Value;
        return uid;
    }

    private void OnEquip(DidEquipEvent ev) => Changed(ev.Equipee, ev.Slot, ev.Equipment, true);
    private void OnUnequip(DidUnequipEvent ev) => Changed(ev.Equipee, ev.Slot, ev.Equipment, false);

    private void Changed(EntityUid uid, string slot, EntityUid item, bool equipping)
    {
        if (slot == "shoes" && !TerminatingOrDeleted(uid))
        {
            SwapTracks(uid, equipping ? uid : item, equipping ? item : uid);
            RefreshGrip(uid);
            Refresh(uid);
        }
        if (slot is "outerClothing" or "jumpsuit" && !TerminatingOrDeleted(uid))
            Refresh(uid);
    }

    private void OnExamine(Entity<WGCoatingComponent> ent, ref ExaminedEvent args)
    {
        var stain = ent.Comp.Visible;
        if (!args.IsInDetailsRange || stain.Coverage <= 0f)
            return;

        var wet = stain.WetUntil > _time.CurTime;
        if (stain.Finish == WGFinish.Acid)
        {
            if (wet)
                args.PushMarkup(Loc.GetString("wg-coating-bubbling", ("target", Identity.Entity(ent, EntityManager))));
            return;
        }

        if (!wet && Fades(stain.Finish) ||
            stain.Finish == WGFinish.Water && CompOrNull<WGWarmthComponent>(ent)?.Wetness >= 0.2f)
            return;

        var reagent = CompOrNull<WGCoatingComponent>(Surface(ent))?.Reagent;
        var liquid = stain.Finish switch
        {
            WGFinish.Alcohol => Loc.GetString("wg-coating-alcohol"),
            WGFinish.Blood => Loc.GetString("wg-coating-blood"),
            WGFinish.Water => Loc.GetString("wg-coating-water"),
            WGFinish.Spatter => Loc.GetString("wg-coating-spit"),
            WGFinish.Oil when reagent is null or "Oil" => Loc.GetString("wg-coating-oil"),
            _ when reagent != null && _proto.TryIndex<ReagentPrototype>(reagent, out var proto) && proto.Recognizable
                => proto.LocalizedName,
            _ => Loc.GetString("wg-coating-unknown"),
        };
        var id = !wet ? "wg-coating-stained" : stain.Soaked(_time.CurTime) ? "wg-coating-soaked" : "wg-coating-damp";
        args.PushMarkup(Loc.GetString(id, ("target", Identity.Entity(ent, EntityManager)), ("liquid", liquid)));
        if (stain.Finish == WGFinish.Blood)
        {
            var age = !wet ? "wg-blood-dried" : stain.Freshness(_time.CurTime) < 1f ? "wg-blood-drying" : "wg-blood-fresh";
            args.PushMarkup(Loc.GetString(age));
        }
    }

    private static bool Fades(WGFinish finish) => finish is WGFinish.Water or WGFinish.Alcohol or WGFinish.Spatter;

    private static readonly ProtoId<WGSurfaceChemistryPrototype> Profile = "WGSurfaceChemistry";
    private WGSurfaceChemistryPrototype Chemistry => _proto.Index(Profile);

    private void OnTouch(ref WGSurfaceTouchEvent ev)
    {
        var uid = ev.Target;
        if (TerminatingOrDeleted(uid) || !CanCoat(uid) || ev.Mixture.GetPrimaryReagentId() is not { } main)
            return;

        if (TryCoatAcid(uid, ev.Mixture))
            return;

        var dose = ev.Mixture.GetReagentQuantity(main).Float();
        var profile = Chemistry.Reagents.GetValueOrDefault(main.Prototype);
        var finish = profile?.Finish ?? WGFinish.Stain;
        if (main.Prototype == "SpaceCleaner")
            Wash(uid, dose * 0.5f);
        else if (finish == WGFinish.Water)
            Rinse(uid, dose);
        else
        {
            Stain(uid, ev.Mixture.GetColor(_proto), finish,
                finish == WGFinish.Alcohol ? Math.Min(0.35f, dose / 45f) : dose / 18f, main.Prototype);
            if (finish == WGFinish.Blood)
                NoteMixture(uid, ev.Mixture);
            ApplyResidue(uid, ev.Mixture, main.Prototype, dose, profile);
        }
    }

    /// <summary>Restore the saved surface without replaying the original chemical exposure.</summary>
    private void OnCoatingStartup(Entity<WGCoatingComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.Own.Coverage > 0)
            Refresh(ent);
    }

    /// <summary>Apply a stain without creating a second chemical exposure, for example from a Wolfmed spurt.</summary>
    public void Stain(EntityUid target, Color tint, WGFinish finish, float amount, string? reagent = null)
        => Deposit(target, tint, finish, amount, reagent, null);

    private void Deposit(EntityUid target, Color tint, WGFinish finish, float amount, string? reagent, TimeSpan? transferUntil)
    {
        if (amount <= 0 || !CanCoat(target) || TerminatingOrDeleted(target))
            return;

        var uid = Surface(target);
        var comp = EnsureComp<WGCoatingComponent>(uid);
        var old = comp.Own;
        var seed = old.Coverage > 0 ? old.Seed : _random.NextFloat(1, 100);
        if (old.Coverage > 0 && !Fades(old.Finish) && finish == WGFinish.Spatter)
            return;
        if (old.Coverage > 0 && !Fades(old.Finish) && finish == WGFinish.Alcohol)
        {
            // Antiseptic wets an existing mark without painting over it or washing it away.
            comp.Own = old with { WetUntil = _time.CurTime + TimeSpan.FromSeconds(9) };
            Refresh(uid);
            if (uid != target)
                Refresh(target);
            return;
        }
        NoteDeposit(comp, old, new WGStain(tint.WithAlpha(1f), finish, amount, seed, default), reagent, transferUntil != null);
        if (old.Coverage > 0 && !Fades(old.Finish))
        {
            tint = Color.InterpolateBetween(old.Tint, tint, amount / (amount + old.Coverage));
            if (old.Coverage > amount)
            {
                finish = old.Finish;
                reagent = comp.Reagent;
            }
            amount += old.Coverage;
        }
        comp.Reagent = reagent;
        var until = transferUntil ?? _time.CurTime + TimeSpan.FromSeconds(Fades(finish) ? 9 : 35);
        if (transferUntil != null && old.WetUntil > until)
            until = old.WetUntil;
        comp.Own = new WGStain(tint.WithAlpha(1f), finish, Math.Min(1f, amount), seed, until);
        Refresh(uid);
        if (uid != target)
            Refresh(target);
    }

    private void Rinse(EntityUid target, float dose)
    {
        var uid = Surface(target);
        _warmth.Splash(target, dose);
        WashResidue(target, dose * 0.12f);
        WashAcid(uid, dose * 0.12f);
        var stain = CompOrNull<WGCoatingComponent>(uid)?.Own ?? default;
        if (!Fades(stain.Finish) && stain.Coverage > dose * 0.12f)
        {
            WashStain(target, uid, dose * 0.12f);
            return;
        }

        var comp = EnsureComp<WGCoatingComponent>(uid);
        comp.Own = default;
        comp.IgnitionHeat = 0;
        Stain(target, Color.FromHex("#94CFEF"), WGFinish.Water, Math.Min(0.7f, dose / 10f));
    }

    /// <summary>Wash the outside only. Xenonid acid still requires its timed wipe.</summary>
    public void Wash(EntityUid target, float strength = 1f)
        => Wash(target, strength, default);

    /// <summary>
    /// Clears everything off a body's own skin, and its bare soles, but not what it wears. Xenonid acid still requires
    /// its timed wipe.
    /// </summary>
    public void WashBody(EntityUid body)
    {
        const float all = 100f;
        WashAcid(body, all);
        WashStain(body, body, all);
        if (Sole(body) == body)
            WashSoles(body, all);
    }

    /// <summary>
    /// Clears everything off a body's own skin and its worn gloves, and blood off its outermost clothing, but not its
    /// soles. Returns the clothing it cleaned, if any.
    /// </summary>
    public EntityUid? WashHands(EntityUid body)
    {
        WashAcid(body, 1f);
        WashStain(body, body, 1f);
        if (Hands(body) is var gloves && gloves != body)
            Wash(gloves);

        var clothes = Surface(body);
        if (clothes == body || SurfaceMark(clothes) is not { Finish: WGFinish.Blood, Coverage: > 0 })
            return null;

        WashStain(body, clothes, 1f);
        return clothes;
    }

    private void Wash(EntityUid target, float strength, Immersion water)
    {
        var uid = Surface(target);
        WashResidue(target, strength, water);
        WashAcid(uid, strength, water);
        WashStain(target, uid, strength, water);
    }

    private void WashStain(EntityUid target, EntityUid uid, float strength, Immersion water = default)
    {
        if (!TryComp<WGCoatingComponent>(uid, out var comp) || comp.Own.Coverage <= 0)
            return;
        Disperse(water, comp.Own, Math.Min(comp.Own.Coverage, strength));
        var left = comp.Own.Coverage - strength;
        comp.IgnitionHeat *= Math.Max(0, left / comp.Own.Coverage);
        NoteWash(comp, left);
        comp.Own = left <= 0 ? default : comp.Own with { Coverage = left };
        Refresh(uid);
        if (target != uid)
            Refresh(target);
    }

    private void Refresh(EntityUid uid)
    {
        RefreshAppearance(uid);
        if (!HasComp<ClothingComponent>(uid))
            return;

        var wearer = Transform(uid).ParentUid;
        if (HasComp<MobStateComponent>(wearer) && Sole(wearer) == uid && !TerminatingOrDeleted(wearer))
            RefreshAppearance(wearer);
    }

    private void RefreshAppearance(EntityUid uid)
    {
        var stain = XenoAcid(uid) ? CompOrNull<WGCoatingComponent>(uid)?.Visible ?? default : SurfaceMark(Surface(uid));
        Show(uid, stain);
    }

    private void Show(EntityUid uid, WGStain stain)
    {
        var boots = Color.Transparent;
        if (HasComp<MobStateComponent>(uid) && _inventory.TryGetSlotEntity(uid, "shoes", out var sole) &&
            SurfaceMark(sole.Value) is { Finish: WGFinish.Blood, Coverage: > 0 } blood)
            boots = blood.Tint.WithAlpha(blood.Coverage);

        if (stain.Coverage <= 0 && boots.A <= 0)
        {
            if (!TryComp<WGCoatingComponent>(uid, out var existing))
                return;
            if (existing.Own.Coverage <= 0)
            {
                RemComp<WGCoatingComponent>(uid);
                return;
            }
        }
        var comp = EnsureComp<WGCoatingComponent>(uid);
        if (comp.Visible == stain && comp.BootBlood == boots)
            return;
        comp.BootBlood = boots;
        ForgetDry(uid);
        comp.Visible = stain;
        if (stain.Coverage > 0)
            _active.Add(uid);
        else
            _active.Remove(uid);
        Dirty(uid, comp);
    }

    /// <summary>Rinse footprints on entry and wake dried gear that normally sleeps in a container.</summary>
    private void OnImmersion(Entity<MobStateComponent> ent, ref WGLiquidContactEvent args)
    {
        var water = RinseWater(ent, args.Column);
        if (water.Depth <= 0f)
            return;

        WashSoles(ent, 1f, water);
        if (water.Depth < WGSwimming.MinimumDepth)
            return;

        foreach (var item in _inventory.GetHandOrInventoryEntities(ent.Owner, SlotFlags.GLOVES))
        {
            if (HasComp<WGCoatingComponent>(item))
                _active.Add(item);
        }
    }

    private readonly record struct Immersion(EntityUid Grid, Vector2 Origin, float Depth, bool OpenSea);

    private void Disperse(Immersion water, WGStain mark, float amount)
    {
        if (water.Depth > 0f && mark.Finish != WGFinish.Water &&
            (!Fades(mark.Finish) || mark.WetUntil > _time.CurTime))
            _sea.Disperse(water.Grid, water.Origin, water.OpenSea ? water.Depth : 0f, mark.Tint, amount);
    }

    /// <summary>Only clean water rinses. Check sea patches on both levels and the actual mix in a basin.</summary>
    private Immersion RinseWater(EntityUid uid, WGLiquidColumn column)
    {
        var water = _sea.Sample(uid, column);
        if (!water.Clean)
            return default;
        var position = _transform.WithEntityId(Transform(uid).Coordinates, water.Grid).Position;
        return new Immersion(water.Grid, position, water.Depth, water.Sea);
    }

    /// <summary>Only exposed gear gets wet. The wearer already handles the outer garment.</summary>
    private bool RinseGear(EntityUid item, EntityUid wearer)
    {
        if (!HasComp<MobStateComponent>(wearer) ||
            !_water.IsWet(wearer) && !_water.OpenSea(Transform(wearer)))
            return false;

        var shoes = Sole(wearer) == item;
        if (!shoes && Hands(wearer) != item && !_hands.IsHolding(wearer, item))
            return false;

        var water = RinseWater(wearer, _water.Contact(wearer));
        if (water.Depth <= 0f)
            return false;
        if (shoes)
        {
            WashSoles(wearer, 1f, water);
            return true;
        }

        if (water.Depth < WGSwimming.MinimumDepth)
            return false;

        Wash(item, 0.35f, water);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateAcid();
        if (_time.CurTime < _next)
            return;
        _next = _time.CurTime + TimeSpan.FromSeconds(2);
        UpdateResidue();
        UpdateDryBlood();
        UpdateExposed();
    }

    /// <summary>Wash or dry each exposed surface once, even when the visible garment changes.</summary>
    internal void UpdateExposed()
    {
        _exposed.AddRange(_active);
        foreach (var uid in _exposed)
        {
            if (!TryComp<WGCoatingComponent>(uid, out var stain) || TerminatingOrDeleted(uid) || MetaData(uid).EntityPaused)
                continue;
            if (stain.Own.WetUntil <= _time.CurTime)
                stain.IgnitionHeat = 0;
            var fades = Fades(stain.Visible.Finish);
            if (fades && stain.Visible.WetUntil <= _time.CurTime)
            {
                WashStain(uid, Surface(uid), 1f);
                Refresh(uid);
                continue;
            }
            if (stain.Visible.Finish == WGFinish.Water)
                continue;
            var xform = Transform(uid);
            if (xform.ParentUid != xform.GridUid &&
                !(TryComp<BuckleComponent>(uid, out var buckle) && buckle.BuckledTo == xform.ParentUid))
            {
                if (!RinseGear(uid, xform.ParentUid) && stain.Visible.WetUntil <= _time.CurTime)
                    _active.Remove(uid);
                continue;
            }
            if (xform.Anchored && stain.Visible.WetUntil <= _time.CurTime)
            {
                _active.Remove(uid);
                if (stain.Visible.Finish == WGFinish.Blood)
                {
                    if (!_dryNodes.ContainsKey(uid))
                        _dryNodes.Add(uid, _dryBlood.AddLast(uid));
                }
                continue;
            }
            if (xform.GridUid is not { } grid)
                continue;
            var water = RinseWater(uid, _water.Contact(uid));
            if (water.Depth >= 0.45f)
                Wash(uid, 0.35f, water);
            else if (!fades && xform.MapUid is { } map && _weather.GetPrecipitation(map).Rain > 0 &&
                     _turf.TryGetTileRef(xform.Coordinates, out var tile) &&
                     _weather.IsOpen(grid, ExposedTile(tile.Value.GridIndices, stain.Visible)))
                Wash(uid, 0.07f);
        }
        _exposed.Clear();
    }

    /// <summary>A wall is a weather blocker. Check the tile in front of the stained face.</summary>
    private static Vector2i ExposedTile(Vector2i at, WGStain stain) =>
        at + new Vector2i((int) MathF.Round(stain.Face.X), (int) MathF.Round(stain.Face.Y));

    private void ForgetDry(EntityUid uid)
    {
        if (_dryNodes.Remove(uid, out var node))
            _dryBlood.Remove(node);
    }

    /// <summary>Revisit a bounded number of dried fixtures so a later rainstorm can still wash them.</summary>
    private void UpdateDryBlood()
    {
        var count = Math.Min(DryWashBudget, _dryBlood.Count);
        for (var i = 0; i < count; i++)
        {
            var node = _dryBlood.First!;
            var uid = node.Value;
            _dryBlood.RemoveFirst();
            _dryBlood.AddLast(node);
            if (_active.Contains(uid) || !TryComp<WGCoatingComponent>(uid, out var stain) ||
                stain.Visible.Finish != WGFinish.Blood)
            {
                ForgetDry(uid);
                continue;
            }

            var xf = Transform(uid);
            if (!xf.Anchored)
            {
                ForgetDry(uid);
                _active.Add(uid);
            }
            else if (!MetaData(uid).EntityPaused && RinseWater(uid, _water.Contact(uid)) is { Depth: >= 0.45f } water)
                Wash(uid, 0.35f, water);
            else if (!MetaData(uid).EntityPaused && xf.MapUid is { } map && _weather.GetPrecipitation(map).Rain > 0 &&
                     _turf.TryGetTileRef(xf.Coordinates, out var tile) &&
                     _weather.IsOpen(tile.Value.GridUid, ExposedTile(tile.Value.GridIndices, stain.Visible)))
                Wash(uid, 0.14f);
        }
    }
}
