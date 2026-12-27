using Content.Shared.Alert;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSkrell.SecondSkin;

/// <summary>A Skrell who can sweat a coat of mucus and spread it on someone.</summary>
[RegisterComponent, Access(typeof(WGSkrellSecondSkinSystem))]
public sealed partial class WGSkrellMucusComponent : Component
{
    /// <summary>The question someone else has to answer first.</summary>
    [DataField]
    public ProtoId<AlertPrototype> AskAlert = "WGSecondSkinAsk";

    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(30);

    /// <summary>How long it takes to spread on oneself, and on someone else.</summary>
    [DataField]
    public TimeSpan SelfTime = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan FriendTime = TimeSpan.FromSeconds(4);

    /// <summary>How long a coat lasts.</summary>
    [DataField]
    public TimeSpan Lasts = TimeSpan.FromMinutes(3);

    /// <summary>The share of each blow or cut a coat takes, and how much damage it takes in all.</summary>
    [DataField]
    public float Guard = 0.25f;

    [DataField]
    public float Soaks = 60f;

    /// <summary>What electricity does to its wearer, against bare skin.</summary>
    [DataField]
    public float Shock = 1.5f;
}
