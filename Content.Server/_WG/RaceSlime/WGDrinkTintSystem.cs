using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared._WG.RaceSlime;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.IdentityManagement.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceSlime;

/// <summary>Colours a slime with what it drank enough of, and clears it when the time is up.</summary>
public sealed partial class WGDrinkTintSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private WGSlimeReadySystem _ready = default!;

    /// <summary>The group of reagents an onlooker knows by name.</summary>
    private const string Drinks = "Drinks";

    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(5);

    private TimeSpan _nextTick;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDrinkTintComponent, WGDrankEvent>(OnDrank);
        SubscribeLocalEvent<WGDrinkTintComponent, ExaminedEvent>(OnExamined);
    }

    private void OnDrank(Entity<WGDrinkTintComponent> ent, ref WGDrankEvent args)
    {
        // Sips from long ago have faded like the colour would have.
        if (_timing.CurTime - ent.Comp.LastSip > ent.Comp.Duration)
            ent.Comp.Sips.Clear();

        ent.Comp.LastSip = _timing.CurTime;
        foreach (var (reagent, quantity) in args.Drunk.Contents)
        {
            if (ent.Comp.Clear.Contains(reagent.Prototype) ||
                !_prototypes.TryIndex<ReagentPrototype>(reagent.Prototype, out var drink) ||
                WGDrinkTintComponent.Strength(drink.SubstanceColor) < ent.Comp.MinStrength)
                continue;

            var total = ent.Comp.Sips.GetValueOrDefault(drink.ID) + quantity;
            ent.Comp.Sips[drink.ID] = total;
            if (total < ent.Comp.Needed)
                continue;

            Colour(ent, drink);
            return;
        }
    }

    private void Colour(Entity<WGDrinkTintComponent> ent, ReagentPrototype drink)
    {
        if (ent.Comp.Drink?.Id != drink.ID)
            _ready.Tell(ent, "wg-slime-tint-start");

        ent.Comp.Sips.Clear();
        ent.Comp.Tint = drink.SubstanceColor.WithAlpha(1f);
        ent.Comp.Drink = drink.ID;
        ent.Comp.EndsAt = _timing.CurTime + ent.Comp.Duration;
        Dirty(ent);
    }

    private void OnExamined(Entity<WGDrinkTintComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.Tint == null || !_ready.ShowsBody(ent, args.Examiner) ||
            !_prototypes.TryIndex(ent.Comp.Drink, out var drink))
            return;

        // Someone in disguise isn't told apart by their last drink.
        var see = new SeeIdentityAttemptEvent();
        RaiseLocalEvent(ent, see);
        if (see.Cancelled)
            return;

        var target = ("target", (object) Identity.Entity(ent, EntityManager));
        args.PushMarkup(drink.Group == Drinks
            ? Loc.GetString("wg-slime-tint-examine-drink", target, ("drink", FormattedMessage.EscapeText(drink.LocalizedName)))
            : Loc.GetString("wg-slime-tint-examine", target));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextTick)
            return;

        _nextTick = _timing.CurTime + TickInterval;
        var query = EntityQueryEnumerator<WGDrinkTintComponent>();
        while (query.MoveNext(out var uid, out var tint))
        {
            if (tint.Tint == null || _timing.CurTime < tint.EndsAt)
                continue;

            tint.Tint = null;
            tint.Drink = null;
            Dirty(uid, tint);
        }
    }
}
