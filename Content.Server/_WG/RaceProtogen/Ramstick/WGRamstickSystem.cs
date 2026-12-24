using Content.Server.Chat.Systems;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._Goobstation.EatToGrow;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared._WG.Stealth;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Components;
using Content.Shared.Damage;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceProtogen.Ramstick;

/// <summary>
/// What happens after a bite of ramstick: a harmless trick for a Protogen, hiccups after too many, and sore teeth for
/// everyone else. The food system decides whose stomach takes it.
/// </summary>
public sealed partial class WGRamstickSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private FoodSystem _food = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRamstickComponent, UseInHandEvent>(OnBite);
        SubscribeLocalEvent<WGRamstickEaterComponent, AfterEatingEvent>(OnEaten);
        SubscribeLocalEvent<WGRamstickEaterComponent, WGVisorLookEvent>(OnLook);
        SubscribeLocalEvent<WGRamstickEaterComponent, EntitySpokeEvent>(OnSpoke);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var query = EntityQueryEnumerator<WGRamstickEaterComponent>();
        while (query.MoveNext(out var uid, out var eater))
        {
            if (_timing.CurTime >= eater.HiccupsUntil || _timing.CurTime < eater.NextHiccup)
                continue;

            eater.NextHiccup = _timing.CurTime + eater.HiccupEvery;
            if (_mobState.IsAlive(uid) && !HasComp<SleepingComponent>(uid) && !_cloaks.IsCloaked(uid))
                Hiccup((uid, eater));
        }
    }

    /// <summary>Someone whose stomach can't take it bites into it anyway. The stick doesn't care.</summary>
    private void OnBite(Entity<WGRamstickComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !HasComp<BodyComponent>(args.User) || _food.IsDigestibleBy(args.User, ent))
            return;

        args.Handled = true;
        if (_food.IsMouthBlocked(args.User, args.User))
            return;

        _damageable.TryChangeDamage(args.User, ent.Comp.ToothDamage, origin: args.User, targetPart: TargetBodyPart.Head);
        _popup.PopupEntity(Loc.GetString("wg-protogen-ramstick-teeth"), args.User, args.User, PopupType.SmallCaution);
    }

    private void OnEaten(Entity<WGRamstickEaterComponent> ent, ref AfterEatingEvent args)
    {
        if (!TryComp<WGRamstickComponent>(args.Food, out var stick))
            return;

        var now = _timing.CurTime;
        ent.Comp.Flavour = stick.Flavour;
        ent.Comp.Until = now + ent.Comp.EffectTime;
        if (stick.Flavour == WGRamstickFlavour.Sparks)
            SpawnAttachedTo(ent.Comp.SparkEffect, Transform(ent).Coordinates);

        _popup.PopupEntity(Loc.GetString(stick.Flavour switch
        {
            WGRamstickFlavour.Shimmer => "wg-protogen-ramstick-shimmer",
            WGRamstickFlavour.Hum => "wg-protogen-ramstick-hum",
            _ => "wg-protogen-ramstick-sparks",
        }), ent, ent);

        ent.Comp.Eaten.RemoveAll(time => now >= time + ent.Comp.Window);
        ent.Comp.Eaten.Add(now);
        if (ent.Comp.Eaten.Count <= ent.Comp.Most)
            return;

        ent.Comp.HiccupsUntil = now + ent.Comp.HiccupTime;
        ent.Comp.NextHiccup = now + TimeSpan.FromSeconds(2);
    }

    private void Hiccup(Entity<WGRamstickEaterComponent> ent)
    {
        _audio.PlayPvs(ent.Comp.Hiccup, ent);
        _popup.PopupEntity(Loc.GetString("wg-protogen-ramstick-hiccup", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Small);
    }

    private void OnLook(Entity<WGRamstickEaterComponent> ent, ref WGVisorLookEvent args)
    {
        if (_timing.CurTime >= ent.Comp.Until)
            return;

        if (ent.Comp.Flavour == WGRamstickFlavour.Shimmer)
            args.Show(WGVisorEffect.Shimmer);
        else if (ent.Comp.Flavour == WGRamstickFlavour.Sparks)
            args.Show(WGVisorEffect.Sparks);
    }

    private void OnSpoke(Entity<WGRamstickEaterComponent> ent, ref EntitySpokeEvent args)
    {
        if (args.IsWhisper || ent.Comp.Flavour != WGRamstickFlavour.Hum || _timing.CurTime >= ent.Comp.Until || _timing.CurTime < ent.Comp.NextHum)
            return;

        ent.Comp.NextHum = _timing.CurTime + ent.Comp.HumEvery;
        _audio.PlayPvs(ent.Comp.Hum, ent);
    }
}
