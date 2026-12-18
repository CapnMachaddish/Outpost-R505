namespace Content.Server._WG.Contracts;

/// <summary>Raised when a character finishes a chapter of their own story, after its rewards; for other systems to build on.</summary>
[ByRefEvent]
public readonly record struct WGContractStoryChapterDoneEvent(WGContractHolder Holder, EntityUid? Mob, string Story, int Chapter);

/// <summary>Raised when a character finishes a story, after its rewards.</summary>
[ByRefEvent]
public readonly record struct WGContractStoryFinishedEvent(WGContractHolder Holder, EntityUid? Mob, string Story);

/// <summary>Raised when a sector event's chapter closes or the story finishes.</summary>
[ByRefEvent]
public readonly record struct WGContractSectorStoryEvent(string Story, int Chapter, bool Finished);
