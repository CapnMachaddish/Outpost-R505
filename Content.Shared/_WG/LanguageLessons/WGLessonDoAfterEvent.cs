using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.LanguageLessons;

/// <summary>One language lesson, run on the pupil with the teacher as the target.</summary>
[Serializable, NetSerializable]
public sealed partial class WGLessonDoAfterEvent : SimpleDoAfterEvent;
