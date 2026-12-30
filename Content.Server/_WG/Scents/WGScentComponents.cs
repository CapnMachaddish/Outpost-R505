using Content.Shared._WG.Scents;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Scents;

/// <summary>What a player's body smells of now. Notes fade by themselves and come off in a wash.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGBodyScentSystem))]
public sealed partial class WGBodyScentComponent : Component
{
    /// <summary>How strong each note was, from 0 to 1, and when.</summary>
    [ViewVariables]
    public Dictionary<ProtoId<WGScentNotePrototype>, WGScentLevel> Notes = new();

    /// <summary>Who noticed this body in passing, and when they may again.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> Noticed = new();
}

public readonly record struct WGScentLevel(float Level, TimeSpan At);

/// <summary>A bottle that leaves its scent on whoever is sprayed.</summary>
[RegisterComponent, Access(typeof(WGPerfumeSystem))]
public sealed partial class WGPerfumeComponent : Component
{
    [DataField(required: true)]
    public ProtoId<WGScentNotePrototype> Note;

    [DataField]
    public int Sprays = 20;

    [DataField]
    public float Strength = 0.7f;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(1.5);
}
