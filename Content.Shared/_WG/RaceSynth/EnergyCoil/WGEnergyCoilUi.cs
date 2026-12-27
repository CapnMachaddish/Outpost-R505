using Content.Shared._WG.RaceSynth.EnergyCoil;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSynth
{
    public sealed partial class WGSynthPanelState
    {
        /// <summary>The energy coil; null when it is missing.</summary>
        public WGCoilEntry? Coil;
    }
}

namespace Content.Shared._WG.RaceSynth.EnergyCoil
{
    /// <summary>The energy coil on the panel.</summary>
    [Serializable, NetSerializable]
    public sealed class WGCoilEntry
    {
        public float Charge;
        public float MaxCharge;

        /// <summary>Above half full: it hums and glows, and an EMP dumps it into the body.</summary>
        public bool Hot;

        /// <summary>The machine that runs on the coil, by name, or empty.</summary>
        public string Feeding = string.Empty;

        /// <summary>Seconds until the coil can fill the next weapon, or 0.</summary>
        public float WeaponWait;
    }

    /// <summary>Move charge from the coil into the Synth's own cell. Only the Synth itself can.</summary>
    [Serializable, NetSerializable]
    public sealed class WGCoilToCellMessage : BoundUserInterfaceMessage;
}
