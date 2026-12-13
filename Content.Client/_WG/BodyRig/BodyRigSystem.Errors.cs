using Content.Shared._WG.BodyRig;
using Content.Shared._WG.LimbTargeting;

namespace Content.Client._WG.BodyRig;

// The texts of errors give the limits of this server, which the rules only give the Fluent ids for.
public sealed partial class BodyRigSystem
{
    /// <summary>What an error says, with this server's limits in it.</summary>
    /// <param name="more">What else the text takes.</param>
    public string ErrorText(string error, params (string, object)[] more)
    {
        var limits = Limits;
        var args = new List<(string, object)>(more)
        {
            ("parts", Math.Min(BodyRigRules.MaxPartsCap, limits.MaxParts)),
            ("holders", limits.MaxHolders),
            ("movers", limits.MaxMovers),
            ("segments", BodyRigRules.MaxSegments),
            ("limbs", WGLimbTargeting.MaxLimb),
            ("pixels", limits.MinPixels),
            ("core", BodyRigRules.CoreMinimum(limits.MinPixels)),
            ("frames", BodyRigRules.MaxTotalFrames),
            ("loopframes", BodyRigRules.MaxLoopFrames),
            ("redrawn", BodyRigRules.MaxRedrawn),
            ("budget", limits.Budget),
            ("maxsize", _cfg.GetCVar(BodyRigCVars.MaxSizeKib)),
        };
        return Loc.GetString(error, args.ToArray());
    }

    /// <summary>What the server's refusal of a save says, with how large a body too large for it is.</summary>
    public string ErrorText(BodyRigSaveResultEvent ev)
    {
        // Rounded up, so a body just over the limit never reads as within it.
        return ErrorText(ev.Error ?? "wg-body-rig-error-failed", ("size", (ev.Size + 1023) / 1024));
    }
}
