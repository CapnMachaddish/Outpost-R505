namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>The consoles a crewman mans as its duty.</summary>
public enum WGCrewConsole : byte
{
    /// <summary>The shuttle console, flown by <see cref="WGPilotDutySystem"/>.</summary>
    Helm,

    /// <summary>A ship-gun console, fired by <see cref="WGGunnerDutySystem"/>.</summary>
    Gunnery,
}

/// <summary>A duty manned at a console: what the console pick and take operators ask of its system.</summary>
public interface IWGCrewConsoleDuty
{
    /// <summary>The duty that mans this console; a crewman given another lets go of it.</summary>
    string Duty { get; }

    /// <summary>Blackboard key the picked console goes in.</summary>
    string ConsoleKey { get; }

    /// <summary>Blackboard key the place to walk to goes in: the console, or a chair at it.</summary>
    string CoordinatesKey { get; }

    /// <summary>The console the crewman should man, with <paramref name="any"/> the nearest however it is laid out.</summary>
    bool TryFindConsole(EntityUid mob, bool any, out EntityUid console);

    /// <summary>Takes the console it stands at, false when it can't.</summary>
    bool TakeConsole(EntityUid mob, EntityUid console);

    /// <summary>Whether it still mans it.</summary>
    bool AtConsole(EntityUid mob);

    /// <summary>Whether a plan that failed (such as one ended by sleep) leaves it on the console.</summary>
    bool KeepsOnFailure(EntityUid mob);

    /// <summary>Lets go of the console.</summary>
    void ReleaseConsole(EntityUid mob);
}

/// <summary>Finds the system that mans each console.</summary>
public static class WGCrewConsoles
{
    public static IWGCrewConsoleDuty Duty(IEntitySystemManager systems, WGCrewConsole console) => console switch
    {
        WGCrewConsole.Helm => systems.GetEntitySystem<WGPilotDutySystem>(),
        _ => systems.GetEntitySystem<WGGunnerDutySystem>(),
    };
}
