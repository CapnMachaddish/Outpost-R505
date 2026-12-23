using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Intimacy;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Inventory;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacyFluidSystem
{
    [Dependency] private GenitalCoverageSystem _coverage = default!;
    [Dependency] private InventorySystem _inventory = default!;

    /// <summary>Find the outer layer actually covering the impact, including folded suits and lowered masks.</summary>
    private EntityUid? Cover(EntityUid body, bool face)
    {
        if (!face)
            return TryComp<GenitalsComponent>(body, out var genitals)
                ? _coverage.GetCoverage((body, genitals, null)).ChestCover : null;

        if (_inventory.TryGetSlotEntity(body, "head", out var head) && CoversMouth(head.Value, false))
            return head;
        return _inventory.TryGetSlotEntity(body, "mask", out var mask) && CoversMouth(mask.Value, true) ? mask : null;
    }

    private bool CoversMouth(EntityUid item, bool fallback) =>
        TryComp<IdentityBlockerComponent>(item, out var blocker)
            ? blocker.Enabled && (blocker.Coverage & IdentityBlockerCoverage.MOUTH) != 0 : fallback;

    private void Stain(EntityUid body, PrivateFluidComponent fluid, bool face, bool clear, bool discreet)
    {
        var stain = new CosmeticStain(clear, discreet, _time.CurTime + TimeSpan.FromSeconds(InteractionStain.DrySeconds));
        if (Cover(body, face) is { } item)
        {
            var mark = EnsureComp<PrivateGarmentStainComponent>(item);
            mark.Recipient = body;
            mark.Player = fluid.Player;
            mark.Stain = stain;
            mark.Face = face;
        }
        else if (face)
            fluid.FaceStain = stain;
        else
            fluid.BodyStain = stain;
    }

    private bool Authorized(PrivateGarmentStainComponent mark) =>
        Allowed(mark.Recipient) && Comp<ActorComponent>(mark.Recipient).PlayerSession.UserId == mark.Player;

    /// <summary>A clean cover hides the skin beneath it. Discreet marks stay private to the original recipient.</summary>
    internal CosmeticStain? VisibleStain(EntityUid body, bool face)
    {
        if (!Allowed(body))
            return null;
        if (Cover(body, face) is { } item)
            return TryComp<PrivateGarmentStainComponent>(item, out var mark) && Authorized(mark)
                && (!mark.Stain.Discreet || body == mark.Recipient) ? mark.Stain : null;
        if (!TryComp<PrivateFluidComponent>(body, out var fluid) || !Owned(body, fluid))
            return null;
        return face ? fluid.FaceStain : fluid.BodyStain;
    }

    private bool CanWipe(EntityUid body) => VisibleStain(body, false) != null || VisibleStain(body, true) != null;

    private void WashSurface(EntityUid body, bool face)
    {
        if (Cover(body, face) is { } item)
            RemComp<PrivateGarmentStainComponent>(item);
        else if (TryComp<PrivateFluidComponent>(body, out var fluid))
        {
            if (face)
                fluid.FaceStain = null;
            else
                fluid.BodyStain = null;
        }
    }

    /// <summary>Refresh worn items together with skin, and loose items at their own world position.</summary>
    private void RefreshGarments(IntimacySystem interactions, HashSet<EntityUid> stained)
    {
        var query = AllEntityQuery<PrivateGarmentStainComponent>();
        while (query.MoveNext(out var item, out var mark))
        {
            var parent = Transform(item).ParentUid;
            if (HasComp<ActorComponent>(parent) && Cover(parent, mark.Face) == item)
                stained.Add(parent);
            else
                interactions.LooseStain(item, mark.Recipient, mark.Stain);
        }
    }
}

/// <summary>Server-only appearance on the garment itself, never a public chemical coating.</summary>
[RegisterComponent]
internal sealed partial class PrivateGarmentStainComponent : Component
{
    internal EntityUid Recipient;
    internal NetUserId Player;
    internal CosmeticStain Stain;
    internal bool Face;
}
