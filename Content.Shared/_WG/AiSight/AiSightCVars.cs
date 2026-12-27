using Robust.Shared.Configuration;

namespace Content.Shared._WG.AiSight;

/// <summary>One switch for each new sense of an AI, so that one can be turned off in a live round.</summary>
[CVarDefs]
public sealed class AiSightCVars
{
    /// <summary>Draws the ship's plans where nothing is seen. Off, the camera static is back, for a body plugged into a helm too.</summary>
    public static readonly CVarDef<bool> Plans =
        CVarDef.Create("wg.ai.plans", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>An AI is told of every machine on its ship and can click it without a camera.</summary>
    public static readonly CVarDef<bool> Machines =
        CVarDef.Create("wg.ai.machines", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Doors, breakers, consoles and other machines see the space round them and show people as shapes. An AI is then not sent
    /// people no camera shows. Off, they are sent and hidden behind the plans, as before.
    /// </summary>
    public static readonly CVarDef<bool> Eyes =
        CVarDef.Create("wg.ai.eyes", true, CVar.SERVERONLY);

    /// <summary>The eye nearest to where an AI looks glows. Turn <see cref="Eyes"/> off with it, as one answers the other.</summary>
    public static readonly CVarDef<bool> Tell =
        CVarDef.Create("wg.ai.tell", true, CVar.SERVERONLY);

    /// <summary>Rooms with a toilet, and rooms behind a door marked private, hold no eyes.</summary>
    public static readonly CVarDef<bool> Quiet =
        CVarDef.Create("wg.ai.quiet_rooms", true, CVar.SERVERONLY);

    /// <summary>Half a second of static where a camera has just gone.</summary>
    public static readonly CVarDef<bool> Dying =
        CVarDef.Create("wg.ai.dying_camera", true, CVar.SERVER | CVar.REPLICATED);
}
