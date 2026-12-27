using System.Numerics;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Contracts;

/// <summary>A storyline of contract chapters saved per character; see <see cref="Requires"/>, <see cref="Admin"/>, <see cref="Rewards"/> and <see cref="Sector"/>.</summary>
[Prototype("wgContractStory")]
public sealed partial class WGContractStoryPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>One or two lines on what the story is about, shown on the Stories tab.</summary>
    [DataField(required: true)]
    public LocId Description;

    /// <summary>What finishing it gives, in words, shown before the first chapter is taken.</summary>
    [DataField(required: true)]
    public LocId Ending;

    /// <summary>Whose story it is: its colour on the Stories tab.</summary>
    [DataField(required: true)]
    public ProtoId<WGContractorPrototype> Contractor;

    /// <summary>Order on the Stories tab.</summary>
    [DataField]
    public int Order;

    [DataField(required: true)]
    public List<WGContractStoryChapter> Chapters = new();

    /// <summary>Offered only to players under this many hours until started; 0 offers it to everyone.</summary>
    [DataField]
    public float NewcomerHours;

    /// <summary>Thalers paid to the holder on finishing the last chapter, besides each chapter's own pay.</summary>
    [DataField]
    public int Reward;

    /// <summary>What else finishing it gives: standing, favours, items and call-ins it opens.</summary>
    [DataField]
    public WGContractStoryRewards Rewards = new();

    /// <summary>What a character needs before it is open to them.</summary>
    [DataField]
    public WGContractStoryRequirements Requires = new();

    /// <summary>Whether it opens only for characters an admin grants it to, as for an event written for a crew.</summary>
    [DataField]
    public bool Admin;

    /// <summary>Whether it is an admin-run sector event, posted for anyone and advanced for the whole sector. Per round.</summary>
    [DataField]
    public bool Sector;

    /// <summary>The picture on its banner on the Stories tab: its world, or Kyphrus. None leaves the starfield bare.</summary>
    [DataField]
    public WGContractStoryArt? Art;
}

/// <summary>One chapter of a story: the contract it is, its name on the Stories tab and what it tells once done.</summary>
[DataDefinition]
public sealed partial class WGContractStoryChapter
{
    /// <summary>The template, given weight 0 so the board never rolls it on its own.</summary>
    [DataField(required: true)]
    public ProtoId<WGContractPrototype> Contract;

    [DataField(required: true)]
    public LocId Title;

    /// <summary>Lore sent when the chapter is done and shown under it after.</summary>
    [DataField]
    public LocId? Debrief;

    /// <summary>What finishing this chapter gives on top of its pay.</summary>
    [DataField]
    public WGContractStoryRewards Rewards = new();

    /// <summary>A sector event's chapter: how many copies are up at once, and how many must be done to move on.</summary>
    [DataField]
    public int Copies = 1;

    [DataField]
    public int Needed = 1;

    /// <summary>A sector event's chapter: said on the cargo channel when it goes up, and when it is done.</summary>
    [DataField]
    public LocId? Announce;

    [DataField]
    public LocId? Done;
}

/// <summary>What a character needs before a story is open to them.</summary>
[DataDefinition]
public sealed partial class WGContractStoryRequirements
{
    /// <summary>Standing needed with the story's contractor.</summary>
    [DataField]
    public int From;

    /// <summary>Stories the character must have finished first.</summary>
    [DataField]
    public List<ProtoId<WGContractStoryPrototype>> After = new();
}

/// <summary>What finishing a story, or one of its chapters, gives besides its pay.</summary>
[DataDefinition]
public sealed partial class WGContractStoryRewards
{
    /// <summary>Standing with contractors, by id.</summary>
    [DataField]
    public Dictionary<ProtoId<WGContractorPrototype>, int> Standing = new();

    /// <summary>Favours the story's contractor owes.</summary>
    [DataField]
    public int Favours;

    /// <summary>Things handed over, each marked to resell for nothing.</summary>
    [DataField]
    public List<WGContractCallInItem> Items = new();

    /// <summary>Thalers on top, for a chapter; a story's own are its <c>reward</c>.</summary>
    [DataField]
    public int Thalers;

    public bool Empty => Standing.Count == 0 && Favours == 0 && Items.Count == 0 && Thalers == 0;
}

/// <summary>A banner picture; <see cref="At"/> aligns the same share of picture and banner, so (1, 0) is the top right.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class WGContractStoryArt
{
    [DataField(required: true)]
    public ResPath Texture;

    /// <summary>Where it sits, as shares of the banner's width and height.</summary>
    [DataField]
    public Vector2 At = new(0.82f, 0.4f);

    /// <summary>Its width on the banner in pixels; its height follows the picture's.</summary>
    [DataField]
    public float Width = 150f;

    /// <summary>Whether it sits over the Coda's static on a dark red, rather than the starfield.</summary>
    [DataField]
    public bool Coda;

    /// <summary>How bright it is drawn: the chart's worlds are brightened to read at a small size, and look best dimmed here.</summary>
    [DataField]
    public float Brightness = 1f;
}
