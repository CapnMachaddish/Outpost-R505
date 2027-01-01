using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.FixedPoint;

namespace Content.Shared._Onyx.Wounds;

/// <summary>
/// Files only what hurts, by body, and recovers a body's parts together, so its own pain is worked out once a second and
/// not once for each part.
/// </summary>
public sealed partial class PainSystem
{
    [Dependency] private SharedBodySystem _wgBody = default!;

    /// <summary>The bodies and loose parts filed for this second.</summary>
    private readonly HashSet<EntityUid> _wgFiled = new();
    private readonly List<Entity<PainComponent, BodyPartComponent>> _wgHurtParts = new();
    private bool _wgFiling;

    /// <summary>Counts the filings; each part and body takes one step in each.</summary>
    private int _wgPeriod;

    /// <summary>The body whose parts are recovering; its own pain follows once they all have.</summary>
    private EntityUid? _wgRecovering;

    /// <summary>Files everything with pain, pain relief, or a pain shock to end or re-arm.</summary>
    private void WGFileHurting()
    {
        _wgFiling = true;
        _wgPeriod++;
        _wgFiled.Clear();
        var hurting = EntityQueryEnumerator<PainComponent>();
        while (hurting.MoveNext(out var uid, out var pain))
        {
            if (pain.Value > FixedPoint2.Zero || pain.Suppression > FixedPoint2.Zero)
                WGFile(uid);
        }

        var shocked = EntityQueryEnumerator<PainShockTargetComponent>();
        while (shocked.MoveNext(out var uid, out var shock))
        {
            if (!shock.Armed || shock.AdrenalineEnds != null)
                WGFile(uid);
        }
    }

    /// <summary>Files an entity under its tick of the second, a part under its body's. Does nothing if it is filed already.</summary>
    private void WGFile(EntityUid uid)
    {
        if (!_wgFiling)
            return;

        if (TryComp(uid, out BodyPartComponent? part) && part.Body is { } body)
            uid = body;

        if (_wgFiled.Add(uid))
            _wgDue.Add(uid);
    }

    /// <summary>
    /// Whether this may recover now. A part filed on its own or with one body and since put on another comes up twice in a
    /// period, and takes its step the first time.
    /// </summary>
    private bool WGTakeStep(PainComponent pain)
    {
        if (pain.WGRecoveredIn == _wgPeriod)
            return false;

        pain.WGRecoveredIn = _wgPeriod;
        return true;
    }

    /// <summary>One second for a body and its parts, or for a part that is on no body.</summary>
    private void WGRecover(EntityUid owner, float elapsed)
    {
        if (TryComp(owner, out PainComponent? pain))
        {
            var first = WGTakeStep(pain);
            if (first)
                DecayPainSuppression((owner, pain), elapsed);

            WGUpdateShock((owner, pain));
            if (TryComp(owner, out BodyPartComponent? loose))
            {
                if (first)
                    RecoverPain((owner, pain), elapsed, loose);

                return;
            }
        }

        _wgHurtParts.Clear();
        foreach (var (uid, part) in _wgBody.GetBodyChildren(owner))
        {
            if (TryComp(uid, out PainComponent? partPain) &&
                (partPain.Value > FixedPoint2.Zero || partPain.Suppression > FixedPoint2.Zero) &&
                WGTakeStep(partPain))
                _wgHurtParts.Add((uid, partPain, part));
        }

        if (_wgHurtParts.Count == 0)
            return;

        var changed = false;
        _wgRecovering = owner;
        try
        {
            foreach (var hurt in _wgHurtParts)
            {
                if (TerminatingOrDeleted(hurt.Owner))
                    continue;

                DecayPainSuppression((hurt.Owner, hurt.Comp1), elapsed);
                changed |= RecoverPain((hurt.Owner, hurt.Comp1), elapsed, hurt.Comp2);
            }
        }
        finally
        {
            _wgRecovering = null;
        }

        // The value given is only a fallback: a body's pain is always worked out from its parts.
        if (changed && pain != null)
            SetPain((owner, pain), pain.Value);
    }
}
