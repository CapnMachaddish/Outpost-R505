using System.Numerics;
using Content.Shared._WG.NpcCrew;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.TrenchWar;

/// <summary>One army of a trench war: who its soldiers are and how they sound.</summary>
[DataDefinition]
public sealed partial class WGTrenchArmy
{
    /// <summary>The crew profile its soldiers' bodies, names and manner come from.</summary>
    [DataField(required: true)]
    public ProtoId<WGCrewProfilePrototype> Profile;

    /// <summary>What a rifleman carries.</summary>
    [DataField(required: true)]
    public ProtoId<StartingGearPrototype> Rifleman;

    /// <summary>What the man who leads a squad carries.</summary>
    [DataField(required: true)]
    public ProtoId<StartingGearPrototype> Leader;

    [DataField(required: true)]
    public ProtoId<NpcFactionPrototype> Faction;

    /// <summary>What a rifleman and a squad's leader are called before their names; the crew role's title when unset.</summary>
    [DataField]
    public LocId? RiflemanTitle;

    [DataField]
    public LocId? LeaderTitle;

    /// <summary>The squad voice its men speak in (NpcSquads).</summary>
    [DataField]
    public string Voice = "common";
}

/// <summary>A squad the war has in the field, and what the war wants of it.</summary>
public sealed class WGTrenchSquad
{
    public EntityUid Squad;

    /// <summary>Which of the plan's two sides it fights for.</summary>
    public int Side;

    /// <summary>The fire steps it mans, as indexes into its side's list.</summary>
    public List<int> Steps = new();

    /// <summary>Men still to arrive: a squad is brought up over a few ticks, not all at once.</summary>
    public int Pending;

    /// <summary>Where the rest of it comes up.</summary>
    public Vector2i Muster;

    /// <summary>Where on the ground its first fire step is: which party of players it is fighting in front of.</summary>
    public Vector2 Home;

    /// <summary>The party it stands nearest this think, or -1 when it is near none the war is fought round.</summary>
    public int Party = -1;

    /// <summary>Whether it is out on a raid, and when it is to come back from the trench it took.</summary>
    public bool Raiding;
    public TimeSpan? ReturnAt;

    /// <summary>When a squad that broke off goes back up to its fire steps.</summary>
    public TimeSpan? RestUntil;
}

/// <summary>
/// On a trench world's ground: the war. Two armies man their fire trenches near players, raid by turns and are brought
/// up as they fall.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGTrenchWarComponent : Component
{
    /// <summary>The two armies; which holds which side of the front is rolled when the war begins.</summary>
    [DataField]
    public List<WGTrenchArmy> Armies = new();

    /// <summary>Men to a squad, its leader included.</summary>
    [DataField]
    public int SquadSize = 5;

    /// <summary>Squads each army keeps in the field near the players.</summary>
    [DataField]
    public int SquadsPerSide = 3;

    /// <summary>Seconds between one army's raids, at the least and the most.</summary>
    [DataField]
    public float RaidMin = 210f;

    [DataField]
    public float RaidMax = 390f;

    /// <summary>Seconds a raiding squad holds the trench it took before it goes home.</summary>
    [DataField]
    public float RaidHold = 100f;

    /// <summary>Seconds between stray shells into no-man's-land, at the least and the most.</summary>
    [DataField]
    public float ShellMin = 14f;

    [DataField]
    public float ShellMax = 38f;

    /// <summary>No shell of a raid's barrage lands nearer a player than this, in tiles.</summary>
    [DataField]
    public float BarrageClear = 4f;

    /// <summary>No squad is brought up nearer a player than this, in sight or not.</summary>
    [DataField]
    public float Near = 14f;

    /// <summary>
    /// How far a player sees at ordinary zoom, to the corner of the widest view. Nothing is brought up inside it unless
    /// something solid hides it.
    /// </summary>
    [DataField]
    public float View = 17f;

    /// <summary>How much further than <see cref="View"/> someone flying over the ground sees of it.</summary>
    [DataField]
    public float AirView = 2f;

    /// <summary>Players nearer each other than this are one party, with one stretch of the front fought over round them.</summary>
    [DataField]
    public float Party = 40f;

    /// <summary>How many parties the war is fought round at once; the largest come first.</summary>
    [DataField]
    public int Parties = 3;

    /// <summary>Seconds a dead soldier lies before the mud begins to take him.</summary>
    [DataField]
    public float SinkAfter = 150f;

    /// <summary>Seconds the mud takes to close over him.</summary>
    [DataField]
    public float SinkTime = 14f;

    /// <summary>How far from him his issued kit may lie and still go down with him.</summary>
    [DataField]
    public float SinkReach = 2.5f;

    /// <summary>How far from every player a squad is forgotten, and how far along the front the lines are manned.</summary>
    [DataField]
    public float Forget = 85f;

    /// <summary>A squad this far from every player, and unseen, is put straight onto its fire steps: found holding the line.</summary>
    [DataField]
    public float Standing = 45f;

    /// <summary>Seconds the war goes on round where the last players were, once none of them is left alive there.</summary>
    [DataField]
    public float Linger = 300f;

    /// <summary>Where the players last counted were and what each could see, and when.</summary>
    public List<(Vector2 At, float Reach, bool Walls)> Last = new();

    public TimeSpan LastSeen;

    /// <summary>Which army holds each side of the front: indexes into <see cref="Armies"/>.</summary>
    public int[] Holder = { 0, 1 };

    public List<WGTrenchSquad> Squads = new();

    public TimeSpan NextThink;
    public TimeSpan[] NextReinforce = { TimeSpan.Zero, TimeSpan.Zero };
    public TimeSpan[] NextRaid = { TimeSpan.Zero, TimeSpan.Zero };
    public TimeSpan NextShell;

    /// <summary>Shells of a barrage still to land: where and when.</summary>
    public List<(TimeSpan At, Vector2i Cell)> Barrage = new();

    public bool Begun;
}

/// <summary>A soldier the war put in the field: what he was issued, and what the mud is owed once he falls.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGTrenchSoldierComponent : Component
{
    /// <summary>The ground he fights on. Carried off it, he is nobody's to bury.</summary>
    public EntityUid Ground;

    /// <summary>What he was issued. Whatever of it lies loose beside him goes down with him.</summary>
    public List<EntityUid> Kit = new();

    /// <summary>When he died, while he lies dead.</summary>
    public TimeSpan? Fell;

    /// <summary>When the mud closes over him, once it has begun to take him.</summary>
    public TimeSpan? Gone;

    /// <summary>The kit going down with him.</summary>
    public List<EntityUid> Sinking = new();
}
