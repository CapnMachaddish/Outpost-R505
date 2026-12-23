using Content.Shared._EinsteinEngines.Language;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.LanguageLessons;

/// <summary>Lets its owner ask anyone to teach them that person's language.</summary>
[RegisterComponent]
public sealed partial class WGLanguageLearnerComponent : Component
{
    [DataField]
    public WGLessonRules Rules = new();
}

/// <summary>The lesson this player asked for and has no answer to yet, whichever side they are on.</summary>
[RegisterComponent, Access(typeof(WGLanguageLessonSystem))]
public sealed partial class WGLessonRequestComponent : Component
{
    [ViewVariables]
    public EntityUid Pupil;

    [ViewVariables]
    public EntityUid Teacher;

    [ViewVariables]
    public ProtoId<LanguagePrototype> Language;

    [ViewVariables]
    public WGLessonRules Rules = new();
}

/// <summary>The lesson this pupil is in.</summary>
[RegisterComponent, Access(typeof(WGLanguageLessonSystem))]
public sealed partial class WGLessonComponent : Component
{
    [ViewVariables]
    public EntityUid Teacher;

    [ViewVariables]
    public ProtoId<LanguagePrototype> Language;

    [ViewVariables]
    public WGLessonRules Rules = new();

    /// <summary>Where the teacher stood when it began. Moving from there ends the lesson.</summary>
    [ViewVariables]
    public EntityCoordinates TeacherAt;
}

/// <summary>The language the player in this body learned this round. The body doesn't know it, and it goes when they leave.</summary>
[RegisterComponent, Access(typeof(WGLanguageLessonSystem))]
public sealed partial class WGTaughtLanguageComponent : Component
{
    [ViewVariables]
    public ProtoId<LanguagePrototype> Language;
}

/// <summary>The one language a player is learning this round, and how far they are.</summary>
public sealed class WGLessonRecord
{
    public ProtoId<LanguagePrototype> Language;

    /// <summary>Lessons finished.</summary>
    public int Lessons;

    /// <summary>Whether the last lesson is done and the language understood.</summary>
    public bool Learned;

    /// <summary>When the next lesson can begin.</summary>
    public TimeSpan NextLesson;
}
