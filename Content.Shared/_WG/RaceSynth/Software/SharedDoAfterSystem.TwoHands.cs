using Content.Shared._WG.RaceSynth.Software;

namespace Content.Shared.DoAfter;

public abstract partial class SharedDoAfterSystem
{
    /// <summary>Whether a job goes on though its user has another hand active now.</summary>
    private bool WgKeepsWorking(DoAfter doAfter)
    {
        var ev = new WGDoAfterHandSwapEvent(doAfter);
        RaiseLocalEvent(doAfter.Args.User, ref ev);
        return ev.Keep;
    }

    /// <summary>Changes how long a running job takes. Only this system may write to a job.</summary>
    public void WgSetDelay(DoAfter doAfter, TimeSpan delay)
    {
        doAfter.Args.Delay = delay;
    }
}
