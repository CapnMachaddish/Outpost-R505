using Content.Shared._Mono.Company;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Warcry;

/// <summary>A faction's warcry: who is given it, who answers it, and what answering does.</summary>
[Prototype("wgWarcry")]
public sealed partial class WGWarcryPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Members of these companies are given the cry when they spawn.</summary>
    [DataField(required: true)]
    public List<ProtoId<CompanyPrototype>> Criers = new();

    /// <summary>Members of these companies answer the cry.</summary>
    [DataField(required: true)]
    public List<ProtoId<CompanyPrototype>> Rallies = new();

    [DataField]
    public EntProtoId Action = "WGActionWarcry";

    /// <summary>How far the cry carries, in tiles.</summary>
    [DataField]
    public float Range = 9f;

    /// <summary>How long those who answer endure, in seconds.</summary>
    [DataField]
    public float Duration = 30f;

    /// <summary>How long after answering before the same body can answer again, in seconds.</summary>
    [DataField]
    public float Rest = 300f;

    /// <summary>Pain taken off at the start, wearing away to nothing over <see cref="Duration"/>.</summary>
    [DataField]
    public FixedPoint2 PainSuppression = 60;

    /// <summary>What stamina damage is multiplied by while enduring.</summary>
    [DataField]
    public float StaminaCoefficient = 0.5f;

    /// <summary>The outline drawn round those who answer.</summary>
    [DataField]
    public Color AuraColor = Color.FromHex("#4b92db");

    /// <summary>The cry's voices, by the scream of the body crying. A scream in none is used as the cry itself.</summary>
    [DataField]
    public List<WGWarcryVoice> Voices = new();

    /// <summary>What a body's own scream is pitched by when it is used as the cry.</summary>
    [DataField]
    public float ScreamPitch = 0.9f;

    /// <summary>The cry of a body with no scream of its own.</summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>What the crier shouts, one picked each time. None for a wordless cry.</summary>
    [DataField]
    public List<LocId> Shouts = new();
}

/// <summary>One voice of a warcry, and the screams whose bodies cry with it.</summary>
[DataDefinition]
public sealed partial class WGWarcryVoice
{
    /// <summary>The screams this voice is for: sound collection ids, or audio paths starting with a slash.</summary>
    [DataField(required: true)]
    public List<string> Screams = new();

    [DataField(required: true)]
    public SoundSpecifier Sound = default!;

    /// <summary>The cry of a female body, where it differs.</summary>
    [DataField]
    public SoundSpecifier? Female;
}
