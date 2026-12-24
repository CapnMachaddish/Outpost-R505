using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Alert;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.LanguageLessons;

/// <summary>The limits on language lessons. They sit on the component that lets someone ask for lessons or offer them.</summary>
[DataDefinition]
public sealed partial class WGLessonRules
{
    /// <summary>How many lessons it takes to understand the language.</summary>
    [DataField]
    public int Lessons = 3;

    /// <summary>How long a lesson takes.</summary>
    [DataField]
    public TimeSpan Length = TimeSpan.FromSeconds(30);

    /// <summary>How long after a lesson the pupil can have the next one.</summary>
    [DataField]
    public TimeSpan Spacing = TimeSpan.FromMinutes(5);

    /// <summary>How close pupil and teacher stay, in tiles.</summary>
    [DataField]
    public float Range = 2f;

    /// <summary>How long the other player has to answer.</summary>
    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    /// <summary>Whether the teacher has to be born to the language. Otherwise any they know without a translator will do.</summary>
    [DataField]
    public bool NativeTeacher = true;

    /// <summary>Whether only languages sold as a trait can be taught.</summary>
    [DataField]
    public bool SoldAsTrait = true;

    /// <summary>Languages that can be taught although no trait sells them.</summary>
    [DataField]
    public HashSet<ProtoId<LanguagePrototype>> AlsoTaught = new();

    /// <summary>Whether both have to stay seated.</summary>
    [DataField]
    public bool Seated;

    /// <summary>
    /// Whether the next lesson begins by itself, until the language is learned or one of the two gets up. Only without
    /// <see cref="Spacing"/>: nothing starts a lesson again after a wait.
    /// </summary>
    [DataField]
    public bool GoesOn;

    /// <summary>Whether the teacher can only have one pupil at a time.</summary>
    [DataField]
    public bool OnePupil;

    /// <summary>The alert the other player clicks to agree. Its click event is WGAskAlertEvent.</summary>
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGLanguageLesson";
}
