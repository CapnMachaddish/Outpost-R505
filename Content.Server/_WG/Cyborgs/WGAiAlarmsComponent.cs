using Content.Shared._WG.Cyborgs;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Server._WG.Cyborgs;

/// <summary>On an AI's brain: what is known to be wrong on its ship, and the alarms it was given. Not saved.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGAiAlarmsComponent : Component
{
    /// <summary>The player the rest is kept for; another one starts afresh.</summary>
    [ViewVariables]
    public NetUserId? User;

    /// <summary>The grid the rest is about.</summary>
    [ViewVariables]
    public EntityUid? Ship;

    /// <summary>Whether the ship was looked over once. What was already so then raises no alarm.</summary>
    [ViewVariables]
    public bool Primed;

    [ViewVariables(VVAccess.ReadWrite)]
    public bool Muted;

    /// <summary>When the menu may look at the ship's consoles again.</summary>
    public TimeSpan NextLook;

    /// <summary>Holes the ship is venting through.</summary>
    public List<Vector2i> Venting = new();

    /// <summary>Tiles on fire.</summary>
    public List<Vector2i> Burning = new();

    /// <summary>APCs without power from the grid.</summary>
    public HashSet<EntityUid> DeadApcs = new();

    /// <summary>Strangers aboard, or who were within the last minute.</summary>
    public Dictionary<EntityUid, Stranger> Strangers = new();

    /// <summary>
    /// Players known as crew, by the name they had: the body that was known, and when it was last aboard. A new body of
    /// the same player and name is crew too.
    /// </summary>
    public Dictionary<(NetUserId User, string Name), (EntityUid Body, TimeSpan LastAboard)> Crew = new();

    /// <summary>Cyborgs that were aboard at the first look, or before anyone was in them.</summary>
    public HashSet<EntityUid> Cyborgs = new();

    /// <summary>What each kind has to say at its next turn, and when that is.</summary>
    public Dictionary<WGAiAlarmKind, Pending> Waiting = new();

    /// <summary>The latest alarms, newest first.</summary>
    public List<Alarm> Alarms = new();

    public int NextId;

    public sealed class Stranger
    {
        public TimeSpan LastAboard;

        /// <summary>Whether a camera has shown them, so their place was given.</summary>
        public bool Shown;
    }

    public sealed class Pending
    {
        public int Count;
        public EntityCoordinates? At;
        public TimeSpan Next;
    }

    public sealed record Alarm(int Id, WGAiAlarmKind Kind, int Count, EntityCoordinates? At, TimeSpan Time);
}
