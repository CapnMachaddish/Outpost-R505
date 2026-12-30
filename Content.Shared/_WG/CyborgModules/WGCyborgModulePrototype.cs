using Robust.Shared.Prototypes;

namespace Content.Shared._WG.CyborgModules;

/// <summary>A cyborg module a character can buy once and start every shift with when they play a cyborg.</summary>
[Prototype("wgCyborgModule")]
public sealed partial class WGCyborgModulePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>The module that is fitted. One a safety deposit box refuses may not be sold.</summary>
    [DataField(required: true)]
    public EntProtoId Module;

    /// <summary>The one-time price in thalers.</summary>
    [DataField(required: true)]
    public int Price;

    /// <summary>A type's standard module that has to make room for this one, as the game refuses both together.</summary>
    [DataField]
    public EntProtoId? Replaces;

    /// <summary>Sort order on the page, lowest first.</summary>
    [DataField]
    public int Order;
}
