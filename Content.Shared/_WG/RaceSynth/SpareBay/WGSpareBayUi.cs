using Content.Shared._WG.RaceSynth.SpareBay;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSynth
{
    public sealed partial class WGSynthPanelState
    {
        /// <summary>The cradle in the spare slot; null while the brick, or nothing, is there.</summary>
        public WGSpareBayEntry? Spare;
    }
}

namespace Content.Shared._WG.RaceSynth.SpareBay
{
    /// <summary>The spare bay on the panel.</summary>
    [Serializable, NetSerializable]
    public sealed class WGSpareBayEntry
    {
        /// <summary>The module's name, or empty when the cradle holds none.</summary>
        public string Module = string.Empty;

        /// <summary>What the module folds out, by name.</summary>
        public List<string> Tools = new();

        /// <summary>The tools are out.</summary>
        public bool Out;

        /// <summary>Seconds the tools stay locked in, or 0.</summary>
        public float Lock;

        /// <summary>Charge a second the tools draw while out.</summary>
        public float DrawRate;

        /// <summary>The module can be pulled now: the bay is open.</summary>
        public bool CanPull;
    }

    /// <summary>Fold the tools out or in. Only the Synth itself can.</summary>
    [Serializable, NetSerializable]
    public sealed class WGSpareToolsMessage(bool @out) : BoundUserInterfaceMessage
    {
        public readonly bool Out = @out;
    }

    /// <summary>Pull the module out of the open bay.</summary>
    [Serializable, NetSerializable]
    public sealed class WGSparePullMessage : BoundUserInterfaceMessage;
}
