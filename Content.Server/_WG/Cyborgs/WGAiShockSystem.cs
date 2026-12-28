using Content.Server.Administration.Logs;
using Content.Server.Power.EntitySystems;
using Content.Shared.Database;
using Content.Shared.Electrocution;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Makes a door buzz for everyone near it for <see cref="Warning"/> before an AI's shock is on. Whatever the shock needs
/// is checked again at the end, so cutting the door's power or AI wire in time stops it, and so does an AI that switches the shock off.
/// </summary>
public sealed partial class WGAiShockSystem : EntitySystem
{
    /// <summary>How long a door buzzes first.</summary>
    public static readonly TimeSpan Warning = TimeSpan.FromSeconds(1);

    private static readonly SoundSpecifier Buzz = new SoundPathSpecifier("/Audio/Machines/buzz-two.ogg");

    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedElectrocutionSystem _electrocution = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;

    /// <summary>Starts the warning on a door. A door that buzzes already keeps its time.</summary>
    public void Start(EntityUid ai, EntityUid door)
    {
        if (HasComp<WGAiShockWarningComponent>(door))
            return;

        var warning = AddComp<WGAiShockWarningComponent>(door);
        warning.Ai = ai;
        warning.At = _timing.CurTime + Warning;
        _audio.PlayPvs(Buzz, door);
    }

    /// <summary>Ends the warning on a door, and with it the shock that would have come.</summary>
    public void Stop(EntityUid door)
    {
        RemComp<WGAiShockWarningComponent>(door);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<WGAiShockWarningComponent>();
        while (query.MoveNext(out var door, out var warning))
        {
            if (_timing.CurTime < warning.At)
                continue;

            RemCompDeferred(door, warning);
            if (!TryComp<ElectrifiedComponent>(door, out var electrified) || !CanShock(warning.Ai, door, electrified))
                continue;

            _electrocution.SetElectrified((door, electrified), true);
            _audio.PlayPvs(electrified.AirlockElectrifyDisabled, door); // The two sounds' names are swapped in the component.
            _adminLog.Add(LogType.WGShipAi, LogImpact.Low, $"{ToPrettyString(warning.Ai):player} shocked {ToPrettyString(door):door} as its AI");
        }
    }

    private bool CanShock(EntityUid ai, EntityUid door, ElectrifiedComponent electrified)
    {
        return !electrified.Enabled
            && !electrified.IsWireCut
            && _power.IsPowered(door)
            && TryComp<StationAiWhitelistComponent>(door, out var machine)
            && machine.Enabled
            && !TerminatingOrDeleted(ai)
            && _stationAi.WGCanAct(ai)
            && _stationAi.WGIsOwn(ai, door);
    }
}
