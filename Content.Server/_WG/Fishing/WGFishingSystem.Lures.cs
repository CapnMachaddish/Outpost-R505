using Content.Shared.Examine;
using Content.Shared.Interaction;

namespace Content.Server._WG.Fishing;

public sealed partial class WGFishingRodComponent
{
    /// <summary>Casts the lure on the line is still good for.</summary>
    [DataField]
    public int LureCasts;

    /// <summary>Scales the wait for a bite while the lure lasts; lower is quicker.</summary>
    [DataField]
    public float LureSpeed = 1f;
}

/// <summary>Something that can be tied to a fishing rod as a lure. It is used up there.</summary>
[RegisterComponent]
public sealed partial class WGFishingLureComponent : Component
{
    /// <summary>Scales the wait for a bite; lower is quicker.</summary>
    [DataField]
    public float BiteSpeed = 0.8f;

    [DataField]
    public int Casts = 10;
}

public sealed partial class WGFishingSystem
{
    /// <summary>Ties a lure to the rod. False if what is used on it isn't one.</summary>
    private bool TryTieLure(Entity<WGFishingRodComponent> rod, ref InteractUsingEvent args)
    {
        if (!TryComp<WGFishingLureComponent>(args.Used, out var lure))
            return false;

        args.Handled = true;
        if (rod.Comp.LureCasts > 0 || TerminatingOrDeleted(args.Used) || EntityManager.IsQueuedForDeletion(args.Used))
        {
            _popup.PopupEntity(Loc.GetString("wg-fish-lure-full"), rod, args.User);
            return true;
        }

        rod.Comp.LureCasts = lure.Casts;
        rod.Comp.LureSpeed = lure.BiteSpeed;
        _popup.PopupEntity(Loc.GetString("wg-fish-lure-tied", ("lure", args.Used)), rod, args.User);
        QueueDel(args.Used);
        return true;
    }

    /// <summary>Takes one cast off the lure, and gives how it scales the wait for a bite.</summary>
    private float UseLure(Entity<WGFishingRodComponent> rod, EntityUid angler)
    {
        if (rod.Comp.LureCasts <= 0)
            return 1f;

        if (--rod.Comp.LureCasts == 0)
            _popup.PopupEntity(Loc.GetString("wg-fish-lure-worn"), rod, angler);

        return rod.Comp.LureSpeed;
    }

    private void ExamineLure(Entity<WGFishingRodComponent> rod, ExaminedEvent args)
    {
        if (rod.Comp.LureCasts > 0)
            args.PushMarkup(Loc.GetString("wg-fish-lure-examine", ("casts", rod.Comp.LureCasts)));
    }
}
