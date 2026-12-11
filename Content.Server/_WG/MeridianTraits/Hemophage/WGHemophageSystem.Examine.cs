using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;

namespace Content.Server._WG.MeridianTraits.Hemophage;

/// <summary>What others see up close: a hungry or starving hemophage's pallor, and a donor's bite mark.</summary>
public sealed partial class WGHemophageSystem
{
    [Dependency] private ExamineSystemShared _examine = default!;

    private void InitializeExamine()
    {
        SubscribeLocalEvent<WGHemophageComponent, ExaminedEvent>(OnHemophageExamined);
        SubscribeLocalEvent<WGBiteMarkComponent, ExaminedEvent>(OnBiteMarkExamined);
    }

    /// <summary>Marks a donor as bitten for <paramref name="duration"/>, or refreshes the mark.</summary>
    private void MarkBitten(EntityUid donor, TimeSpan duration)
    {
        var mark = EnsureComp<WGBiteMarkComponent>(donor);
        var until = _timing.CurTime + duration;
        if (until > mark.Until)
            mark.Until = until;
    }

    private void OnHemophageExamined(Entity<WGHemophageComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || _mobState.IsDead(ent))
            return;

        var key = ent.Comp.Hunger switch
        {
            WGHemophageHunger.Hungry => "wg-hemophage-examine-hungry",
            WGHemophageHunger.Starving => "wg-hemophage-examine-starving",
            _ => null,
        };
        if (key == null)
            return;

        args.PushMarkup(Loc.GetString(key, ("target", Identity.Entity(ent, EntityManager))));
    }

    private void OnBiteMarkExamined(Entity<WGBiteMarkComponent> ent, ref ExaminedEvent args)
    {
        if (_timing.CurTime >= ent.Comp.Until)
        {
            RemCompDeferred<WGBiteMarkComponent>(ent);
            return;
        }

        if (!args.IsInDetailsRange || !_examine.InRangeUnOccluded(args.Examiner, ent.Owner, ent.Comp.ExamineRange))
            return;

        args.PushMarkup(Loc.GetString("wg-hemophage-examine-bite-mark", ("target", Identity.Entity(ent, EntityManager))));
    }
}
