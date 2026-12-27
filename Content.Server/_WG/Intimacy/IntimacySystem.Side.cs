using System.Linq;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Intimacy;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    /// <summary>Whether a tail can do something beside the running action without getting in its way.</summary>
    private bool FitsBeside(Session s, Participant who, IntimacyActionPrototype side)
    {
        if (s.Solo || s.Phase != IntimacyPhase.Active || s.Action is not { } main || !side.Side || side.ID == main.ID
            || side.Intimate && !main.Intimate || !MayStart(s, who, side))
            return false;

        // The tail itself is busy.
        var ownOrgan = who == s.Initiator ? main.Organ : main.TargetOrgan;
        if (ownOrgan is InteractionOrgan.Tail or InteractionOrgan.Maw)
            return false;

        var other = s.Other(who);
        var (site, focus) = other == s.Initiator ? (main.Source, s.Focus) : (main.Target, s.PartnerFocus);
        return side.Target == ContactSite.None || !Overlap(side.Target, site, focus);
    }

    /// <summary>Whether two actions need the same part of one body.</summary>
    private static bool Overlap(ContactSite side, ContactSite main, GenitalSlotFlags focus)
    {
        if (main == ContactSite.Groin)
        {
            main = focus switch
            {
                GenitalSlotFlags.Penis => ContactSite.Penis,
                GenitalSlotFlags.Vagina => ContactSite.Vagina,
                _ => ContactSite.Groin,
            };
        }

        return side == main
            || side == ContactSite.Groin && main is ContactSite.Penis or ContactSite.Vagina
            || main == ContactSite.Groin && side is ContactSite.Penis or ContactSite.Vagina;
    }

    /// <summary>What a player's tail could do beside the running action.</summary>
    private string[] SideChoices(Session s, Participant who)
    {
        return _proto.EnumeratePrototypes<IntimacyActionPrototype>()
            .Where(a => a.Side && a.ID != s.Side?.ID && FitsBeside(s, who, a))
            .OrderBy(a => a.Group.Rank()).ThenBy(a => a.Gain).ThenBy(a => a.ID).Select(a => a.ID).ToArray();
    }

    private void StartSide(Session s, Participant who, string? id)
    {
        if (_time.CurTime < s.NextInput || id is not { Length: > 0 and <= 64 }
            || !_proto.TryIndex<IntimacyActionPrototype>(id, out var side) || side.ID == s.Side?.ID || !FitsBeside(s, who, side))
            return;

        s.NextInput = _time.CurTime + TimeSpan.FromSeconds(2);
        s.Side = side;
        s.SideLead = who;
        s.Revision = ++_revision;
        var key = $"wg-intimacy-describe-{side.ID}";
        Publish(s, who, key, key);
        ShareLine(s, who, key);
    }

    /// <summary>Lets the tail go once it can't go on, which leaves the main action alone.</summary>
    private void CheckSide(Session s)
    {
        if (s.Side is not { } side || FitsBeside(s, s.SideLead!, side))
            return;

        s.Side = null;
        Refresh(s);
    }

    /// <summary>One beat of the tail, at half of what it does alone. It rests while its owner has no stamina for it.</summary>
    private void PerformSide(Session s)
    {
        if (s.Side is not { } side || s.SideLead is not { } lead)
            return;

        var cost = side.Cost(s.Intensity, false) / 2;
        if (!HasEnergy(lead.Body, cost))
            return;

        Spend(lead.Body, cost);
        var other = s.Other(lead);
        Gain(lead, other, (side.GainAt(s.Intensity, true) + 1) / 2, side.PleasureLimit(true));
        Gain(other, lead, (side.GainAt(s.Intensity) + 1) / 2, side.PleasureLimit(false));
    }
}
