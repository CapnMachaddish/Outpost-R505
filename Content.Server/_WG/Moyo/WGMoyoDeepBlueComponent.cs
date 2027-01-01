namespace Content.Server._WG.Moyo;

/// <summary>
/// A body that makes its own deep-blue and takes no blood from outside: no blood pack refills it, by hand, on a drip
/// or in a pod, and it comes back at one flat rate whatever state the body is in. Only deep-blue adds to it: a
/// deep-blue pack (WGMoyoDeepBluePackComponent), deep-blue hung on an IV drip, or deep-blue its chem stream
/// metabolises. Driven by WGMoyoDeepBlueSystem; BloodstreamSystem.TryModifyBloodLevel refuses to add blood to a
/// body that carries this.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoDeepBlueComponent : Component
{
    /// <summary>Units of deep-blue the body makes a second while alive.</summary>
    [DataField]
    public float RefillPerSecond = 0.33f;
}
