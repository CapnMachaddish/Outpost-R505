using Content.Server.NPC.HTN;

namespace Content.Server._WG.Numob.HTN;

/// <summary>What a primitive owns for its plan, including while another step runs.</summary>
public enum MobPlanPurpose : byte { None, CombatTarget, Break, ConsoleSeat }

/// <summary>Declares plan ownership without running a node again.</summary>
public interface IMobPlanPurpose
{
    MobPlanPurpose Purpose { get; }
}

/// <summary>Queries the metadata on a committed plan.</summary>
public static class MobPlan
{
    public static bool Owns(this HTNPlan plan, MobPlanPurpose purpose)
    {
        foreach (var task in plan.Tasks)
        {
            if (task.Operator is IMobPlanPurpose marker && marker.Purpose == purpose)
                return true;
        }

        return false;
    }
}
