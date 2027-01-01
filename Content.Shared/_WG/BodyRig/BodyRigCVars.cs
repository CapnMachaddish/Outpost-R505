using Robust.Shared.Configuration;

namespace Content.Shared._WG.BodyRig;

/// <summary>Server settings for custom bodies. Replicated so the builder can check what the server will.</summary>
[CVarDefs]
public sealed class BodyRigCVars
{
    /// <summary>Whether characters get their custom bodies and players can save new ones.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.body_rig.enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Largest canvas a body may use, 32 or 64.</summary>
    public static readonly CVarDef<int> MaxCanvas =
        CVarDef.Create("wg.body_rig.max_canvas", BodyRigRules.MaxCanvas, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Most parts one body may have.</summary>
    public static readonly CVarDef<int> MaxParts =
        CVarDef.Create("wg.body_rig.max_parts", BodyRigRules.MaxPartsCap, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Most parts of one body that hold items.</summary>
    public static readonly CVarDef<int> MaxHolders =
        CVarDef.Create("wg.body_rig.max_holders", 4, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Most parts of one body that carry it.</summary>
    public static readonly CVarDef<int> MaxMovers =
        CVarDef.Create("wg.body_rig.max_movers", 4, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Speed of a body that nothing carries, as a share of its species'.</summary>
    public static readonly CVarDef<float> LeglessSpeed =
        CVarDef.Create("wg.body_rig.legless_speed", 0.7f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Most parts of one body that have a gear mount.</summary>
    public static readonly CVarDef<int> MaxMounts =
        CVarDef.Create("wg.body_rig.max_mounts", 2, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Most frames each animation of a body may have; 0 turns animations off.</summary>
    public static readonly CVarDef<int> MaxFrames =
        CVarDef.Create("wg.body_rig.max_frames", BodyRigRules.MaxFramesCap, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Most poses a body may have, each an action of its wearer; 0 turns poses off.</summary>
    public static readonly CVarDef<int> MaxPoses =
        CVarDef.Create("wg.body_rig.max_poses", BodyRigRules.MaxPosesCap, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Most loops a body may have, at most <see cref="BodyRigRules.MaxLoopsCap"/>; 0 for none, which also stops those there are.</summary>
    public static readonly CVarDef<int> MaxLoops =
        CVarDef.Create("wg.body_rig.max_loops", BodyRigRules.MaxLoopsCap, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Whether the frames of bodies are made on another thread, and before they are wanted. Without, those that are wanted are made
    /// between two times the screen is drawn, which is what tests go by.
    /// </summary>
    public static readonly CVarDef<bool> FramesAhead =
        CVarDef.Create("wg.body_rig.frames_ahead", true, CVar.CLIENTONLY);

    /// <summary>Fewest pixels, at least half opaque, every facing must show inside the human frame, so no body is invisible.</summary>
    public static readonly CVarDef<int> MinPixels =
        CVarDef.Create("wg.body_rig.min_pixels", 60, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Most bodies a player's library holds.</summary>
    public static readonly CVarDef<int> LibraryLimit =
        CVarDef.Create("wg.body_rig.library_limit", 16, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Most parts a player's library holds.</summary>
    public static readonly CVarDef<int> PartLimit =
        CVarDef.Create("wg.body_rig.part_limit", 32, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// The most a body or part may take up encoded, in KiB. Everyone who sees a body downloads all of it, so this is
    /// what one body costs each of them.
    /// </summary>
    public static readonly CVarDef<int> MaxSizeKib =
        CVarDef.Create("wg.body_rig.max_size_kib", BodyRigCaps.OrdinaryKib, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// The accounts whose bodies may have more animation (<see cref="BodyRigCaps.Raised"/>), by user id or name, with
    /// commas between them. Only one signed in to its account counts, never a guest. An id is safer than a name, which
    /// somebody else can take once its owner gives it up.
    /// </summary>
    public static readonly CVarDef<string> RaisedAccounts =
        CVarDef.Create("wg.body_rig.raised_accounts", string.Empty, CVar.SERVERONLY | CVar.CONFIDENTIAL);

    /// <summary>Whether players can share their bodies and parts with everyone on the server.</summary>
    public static readonly CVarDef<bool> Sharing =
        CVarDef.Create("wg.body_rig.sharing", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Most new bodies and parts a player may add to their library in a day; 0 for no limit. Saving one they have
    /// again doesn't count: the server keeps only a few of its earlier versions.
    /// </summary>
    public static readonly CVarDef<int> DailyLimit =
        CVarDef.Create("wg.body_rig.daily_limit", 20, CVar.SERVER);

    /// <summary>How many days a body nothing uses is kept; 0 keeps it forever.</summary>
    public static readonly CVarDef<int> UnusedDays =
        CVarDef.Create("wg.body_rig.unused_days", 30, CVar.SERVER);

    /// <summary>
    /// Whether the size of a body and its limbs changes what it is hit in, weighs, needs, carries and takes, and whether
    /// hands beyond two leave room for fewer implants.
    /// </summary>
    public static readonly CVarDef<bool> ShapeStats =
        CVarDef.Create("wg.body_rig.shape_stats", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Points a body's parts may cost beyond a human's, at the prices of <see cref="BodyRigCostPrototype"/>; 0 or less
    /// for no limit.
    /// </summary>
    public static readonly CVarDef<int> Budget =
        CVarDef.Create("wg.body_rig.budget", 0, CVar.SERVER | CVar.REPLICATED);
}
