using Content.Server.Medical;
using Content.Shared._Goobstation.EatToGrow;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Server.Body.Components;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;

namespace Content.Server._WG.MeridianTraits.Hemophage;

public sealed partial class WGHemophageSystem
{
    [Dependency] private VomitSystem _vomit = default!;

    /// <summary>Bites and sips seen this tick that the tumor objects to, judged once they have reached the stomach.</summary>
    private readonly Dictionary<EntityUid, PendingIngestion> _pending = new();

    private sealed class PendingIngestion
    {
        public bool BadFood;
        public bool BadDrink;
    }

    private void InitializeDiet()
    {
        SubscribeLocalEvent<WGHemophageComponent, WGDrankEvent>(OnDrank);
        SubscribeLocalEvent<WGHemophageComponent, AfterEatingEvent>(OnAfterEating);
    }

    private void OnDrank(Entity<WGHemophageComponent> ent, ref WGDrankEvent args)
    {
        if (!IsSafeDrink(ent.Comp, args.Drunk))
            Pending(ent).BadDrink = true;
    }

    private void OnAfterEating(Entity<WGHemophageComponent> ent, ref AfterEatingEvent args)
    {
        // Pills are medicine, not food.
        if (HasComp<PillComponent>(args.Food))
            return;

        var bloody = _tag.HasTag(args.Food, ent.Comp.BloodyFoodTag)
            || MetaData(args.Food).EntityPrototype is { } proto && ent.Comp.BloodyFoods.Contains(proto.ID);
        if (!bloody)
            Pending(ent).BadFood = true;
    }

    private PendingIngestion Pending(EntityUid uid)
    {
        if (!_pending.TryGetValue(uid, out var pending))
        {
            pending = new PendingIngestion();
            _pending[uid] = pending;
        }

        return pending;
    }

    /// <summary>
    /// Whether a drink is mostly blood the tumor can take or another safe reagent. Any blood a meal lists counts unless
    /// the meal is refused; a refused blood counts against the drink.
    /// </summary>
    private bool IsSafeDrink(WGHemophageComponent comp, Solution solution)
    {
        if (solution.Volume <= FixedPoint2.Zero)
            return true;

        var safe = FixedPoint2.Zero;
        foreach (var quantity in solution.Contents)
        {
            var reagent = quantity.Reagent.Prototype;
            if (comp.SafeReagents.Contains(reagent) || IsDrinkableBlood(reagent, out _))
                safe += quantity.Quantity;
        }

        return safe >= solution.Volume * comp.SafeDrinkRatio;
    }

    /// <summary>
    /// Judges what the tumor saw go down this tick. A corrupted stomach throws up ordinary food and a corrupted liver an
    /// unsafe drink; a masquerading tumor keeps them down but each such meal adds a little nausea.
    /// </summary>
    private void UpdatePendingIngestion()
    {
        if (_pending.Count == 0)
            return;

        foreach (var (uid, pending) in _pending)
        {
            if (!TryComp<WGHemophageComponent>(uid, out var comp) || !TryComp<BodyComponent>(uid, out var body) || Tolerates(uid, comp))
                continue;

            var rejected = pending.BadFood && HasCorrupted<StomachComponent>((uid, body))
                || pending.BadDrink && HasCorrupted<LiverComponent>((uid, body));

            if (!rejected)
                continue;

            if (TryComp<WGHemophageTraitComponent>(uid, out var trait) && trait.Masquerade)
            {
                AddNausea((uid, comp), comp.MasqueradeNausea);
                continue;
            }

            _popup.PopupEntity(Loc.GetString("wg-hemophage-tasted-awful"), uid, uid, PopupType.MediumCaution);
            Sicken((uid, comp), comp.VileNausea);
            _vomit.Vomit(uid, 0f, 0f);
        }

        _pending.Clear();
    }

    /// <summary>The tumor ignores what goes down while dormant or under a taste suppressor.</summary>
    private bool Tolerates(EntityUid uid, WGHemophageComponent comp)
    {
        if (comp.Dormant)
            return true;

        return TryComp<WGTasteSuppressedComponent>(uid, out var suppressed) && _timing.CurTime < suppressed.Until;
    }
}
