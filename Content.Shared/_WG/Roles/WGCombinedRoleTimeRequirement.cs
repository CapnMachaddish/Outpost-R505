using System.Diagnostics.CodeAnalysis;
using Content.Shared.Localizations;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Roles;

/// <summary>
/// Needs playtime on several roles added together, for jobs that share one ladder of unlocks.
/// </summary>
[UsedImplicitly]
[Serializable, NetSerializable]
public sealed partial class WGCombinedRoleTimeRequirement : JobRequirement
{
    /// <summary>Playtime trackers whose time counts. The first is the one whose department colours the message.</summary>
    [DataField(required: true)]
    public List<ProtoId<PlayTimeTrackerPrototype>> Roles = new();

    /// <summary>How much time they need between them.</summary>
    [DataField(required: true)]
    public TimeSpan Time;

    public override bool Check(IEntityManager entManager,
        IPrototypeManager protoManager,
        HumanoidCharacterProfile? profile,
        IReadOnlyDictionary<string, TimeSpan> playTimes,
        [NotNullWhen(false)] out FormattedMessage? reason)
    {
        reason = new FormattedMessage();

        var total = TimeSpan.Zero;
        foreach (var role in Roles)
        {
            if (playTimes.TryGetValue(role.Id, out var played))
                total += played;
        }

        if (total >= Time != Inverted)
            return true;

        var jobs = entManager.System<SharedJobSystem>();
        var names = new List<string>();
        var colour = Color.Yellow;
        foreach (var role in Roles)
        {
            var id = jobs.GetJobPrototype(role.Id);
            if (!protoManager.TryIndex<JobPrototype>(id, out var job))
                continue;

            if (names.Count == 0 && jobs.TryGetDepartment(id, out var department))
                colour = department.Color;
            names.Add(job.LocalizedName);
        }

        reason = FormattedMessage.FromMarkupPermissive(Loc.GetString(
            Inverted ? "role-timer-role-too-high" : "role-timer-role-insufficient",
            ("time", ContentLocalizationManager.FormatPlaytime(Time - total)),
            ("job", ContentLocalizationManager.FormatListToOr(names)),
            ("departmentColor", colour.ToHex())));
        return false;
    }
}
