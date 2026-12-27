using Content.Server._WG.Liquids;
using Content.Server.Actions;
using Content.Shared._WG.RaceReptilian;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Temperature;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceReptilian;

/// <summary>
/// Shedding: once an hour a lizard's skin goes dull and it can take it off whole. The skin takes what was on it along,
/// and is a keepsake or a piece of leather. It heals nothing, and the new one is thin for a while.
/// </summary>
public sealed partial class WGShedSkinSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private WGCoatingSystem _coating = default!;
    [Dependency] private WGReptilianLookSystem _look = default!;
    [Dependency] private WGReptilianReadySystem _ready = default!;

    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(5);

    /// <summary>How solid a shed skin looks next to the body it came off.</summary>
    private const float SkinAlpha = 0.8f;

    private TimeSpan _nextTick;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShedSkinComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGShedSkinComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGShedSkinComponent, WGShedSkinActionEvent>(OnShed);
        SubscribeLocalEvent<WGShedSkinComponent, WGShedSkinDoAfterEvent>(OnShedDone);
        SubscribeLocalEvent<WGShedSkinComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGFreshSkinComponent, ModifyChangedTemperatureEvent>(OnModifyTemperature);
    }

    private void OnMapInit(Entity<WGShedSkinComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
        StartWait(ent);
    }

    private void OnShutdown(Entity<WGShedSkinComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    private void StartWait(Entity<WGShedSkinComponent> ent)
    {
        ent.Comp.Dull = false;
        ent.Comp.ReadyAt = _timing.CurTime + ent.Comp.Interval;
        _actions.SetCooldown(ent.Comp.ActionEntity, ent.Comp.Interval);
    }

    private void OnShed(Entity<WGShedSkinComponent> ent, ref WGShedSkinActionEvent args)
    {
        TryShed(ent);
    }

    /// <summary>Starts taking the skin off, or says why not.</summary>
    public bool TryShed(Entity<WGShedSkinComponent> ent)
    {
        if (_ready.Refuses(ent))
            return false;

        if (_timing.CurTime < ent.Comp.ReadyAt)
        {
            _ready.Tell(ent, "wg-reptilian-shed-early");
            return false;
        }

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.ShedTime, new WGShedSkinDoAfterEvent(), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
            MultiplyDelay = false,
        };
        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _ready.Tell(ent, "wg-reptilian-shed-start");
        return true;
    }

    private void OnShedDone(Entity<WGShedSkinComponent> ent, ref WGShedSkinDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || _timing.CurTime < ent.Comp.ReadyAt)
            return;

        args.Handled = true;
        StartWait(ent);
        _coating.WashBody(ent);

        var skin = SpawnAtPosition(ent.Comp.Skin, Transform(ent).Coordinates);
        if (TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
        {
            var tint = EnsureComp<WGSkinTintComponent>(skin);
            tint.Color = humanoid.SkinColor.WithAlpha(SkinAlpha);
            Dirty(skin, tint);
        }

        _hands.PickupOrDrop(ent, skin);
        EnsureComp<WGFreshSkinComponent>(ent).EndsAt = _timing.CurTime + ent.Comp.FreshTime;
        _ready.Tell(ent, "wg-reptilian-shed-done");
    }

    private void OnExamined(Entity<WGShedSkinComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !_look.ShowsFace(ent))
            return;

        var target = ("target", (object) Identity.Entity(ent, EntityManager));
        if (HasComp<WGFreshSkinComponent>(ent))
            args.PushMarkup(Loc.GetString("wg-reptilian-shed-examine-fresh", target));
        else if (ent.Comp.Dull)
            args.PushMarkup(Loc.GetString("wg-reptilian-shed-examine-dull", target));
    }

    private void OnModifyTemperature(Entity<WGFreshSkinComponent> ent, ref ModifyChangedTemperatureEvent args)
    {
        if (args.TemperatureDelta < 0f)
            args.TemperatureDelta *= ent.Comp.CoolingCoefficient;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextTick)
            return;

        _nextTick = _timing.CurTime + TickInterval;

        var bodies = EntityQueryEnumerator<WGShedSkinComponent>();
        while (bodies.MoveNext(out var uid, out var shed))
        {
            if (shed.Dull || _timing.CurTime < shed.ReadyAt)
                continue;

            shed.Dull = true;
            _ready.Tell(uid, "wg-reptilian-shed-ready");
        }

        var fresh = EntityQueryEnumerator<WGFreshSkinComponent>();
        while (fresh.MoveNext(out var uid, out var skin))
        {
            if (_timing.CurTime < skin.EndsAt)
                continue;

            _ready.Tell(uid, "wg-reptilian-shed-firm");
            RemCompDeferred(uid, skin);
        }
    }
}
