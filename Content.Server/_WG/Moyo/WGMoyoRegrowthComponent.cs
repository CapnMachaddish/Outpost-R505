using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;

namespace Content.Server._WG.Moyo;

/// <summary>
/// A Moyo grows back what it loses at the edges, one part at a time and paid for in deep-blue: nothing grows while
/// the body is short of it, so never in a fight. The head and the trunk do not come back. The membrane seals a stump
/// once it stops bleeding, and a regrown part wears the markings the lost one did, as does a Moyo part put on by hand
/// with none of its own. Driven by WGMoyoRegrowthSystem.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoRegrowthComponent : Component
{
    /// <summary>Body prototype slots that grow back, and the seconds each takes.</summary>
    [DataField]
    public Dictionary<string, float> Slots = new()
    {
        ["right arm"] = 360f,
        ["left arm"] = 360f,
        ["right leg"] = 360f,
        ["left leg"] = 360f,
        ["right hand"] = 180f,
        ["left hand"] = 180f,
        ["right foot"] = 180f,
        ["left foot"] = 180f,
    };

    /// <summary>Share of its deep-blue the body needs before anything grows.</summary>
    [DataField]
    public float MinBloodLevel = 0.95f;

    /// <summary>Units of deep-blue a second of growth uses up, just under what the body makes.</summary>
    [DataField]
    public float BloodPerSecond = 0.3f;

    /// <summary>Seconds a regrown part's markings take to fade back in to their full colour.</summary>
    [DataField]
    public float MarkingFadeSeconds = 60f;

    /// <summary>The slot growing back now, if any.</summary>
    [ViewVariables]
    public string? Growing;

    /// <summary>Seconds of growth put into that slot so far.</summary>
    [ViewVariables]
    public float Progress;

    /// <summary>Whether the growth is waiting on deep-blue the body does not have; the stall is announced once.</summary>
    [ViewVariables]
    public bool Starved;

    /// <summary>
    /// The markings on each layer of the body while its part was there, so a part grown back can wear them: a fresh
    /// part knows nothing of the body it grows on, and the part that was lost took its own record with it.
    /// </summary>
    [ViewVariables]
    public Dictionary<HumanoidVisualLayers, List<Marking>> Markings = new();

    /// <summary>Markings fading back in on regrown parts.</summary>
    [ViewVariables]
    public List<WGMoyoMarkingFade> Fading = new();

    /// <summary>Slots whose part has come off, which tells a part put back by hand from the body being built.</summary>
    [ViewVariables]
    public HashSet<string> Lost = new();

    /// <summary>Moyo parts put on by hand since the last look, waiting for the markings their layers had.</summary>
    [ViewVariables]
    public List<EntityUid> Attached = new();
}

/// <summary>A marking a regrown part wears, fading from clear to its own colours.</summary>
public sealed class WGMoyoMarkingFade
{
    public MarkingCategories Category;
    public string Id = string.Empty;
    public HumanoidVisualLayers Layer;
    public List<Color> Colors = new();
    public float Elapsed;
}
