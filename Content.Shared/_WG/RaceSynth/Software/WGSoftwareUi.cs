using Content.Shared._WG.RaceSynth.Software;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSynth
{
    public sealed partial class WGSynthPanelState
    {
        /// <summary>The core's memory; null without a Synth's core.</summary>
        public WGSoftwareEntry? Software;
    }
}

namespace Content.Shared._WG.RaceSynth.Software
{
    /// <summary>The core's memory and library on the panel.</summary>
    [Serializable, NetSerializable]
    public sealed class WGSoftwareEntry
    {
        public int Blocks;
        public int Used;

        /// <summary>The program being loaded, by name, or empty.</summary>
        public string Loading = string.Empty;
        public float LoadLeft;

        /// <summary>The limb overclock heat goes into, by name; empty for none, null while heat routing isn't running.</summary>
        public string? HeatLimb;

        /// <summary>The copy coming in over Trinary: the program and who sends it, or empty.</summary>
        public string Copying = string.Empty;
        public string CopyFrom = string.Empty;
        public float CopyLeft;

        public List<WGProgramEntry> Programs = new();
        public List<WGProgramOfferEntry> Offers = new();
    }

    /// <summary>A program in the library.</summary>
    [Serializable, NetSerializable]
    public sealed class WGProgramEntry
    {
        public string Id = string.Empty;
        public string Name = string.Empty;
        public string Description = string.Empty;
        public int Blocks;
        public bool Running;

        /// <summary>Whether there is memory left for it.</summary>
        public bool Fits;

        /// <summary>Whether other Synths can ask for it.</summary>
        public bool Offered;
    }

    /// <summary>A program another Synth offers over Trinary.</summary>
    [Serializable, NetSerializable]
    public sealed class WGProgramOfferEntry
    {
        public NetEntity From;
        public string Name = string.Empty;
        public string Program = string.Empty;
    }

    [Serializable, NetSerializable]
    public sealed class WGProgramLoadMessage(string program) : BoundUserInterfaceMessage
    {
        public readonly string Program = program;
    }

    [Serializable, NetSerializable]
    public sealed class WGProgramCloseMessage(string program) : BoundUserInterfaceMessage
    {
        public readonly string Program = program;
    }

    /// <summary>Send overclock heat into the next limb round.</summary>
    [Serializable, NetSerializable]
    public sealed class WGHeatLimbMessage : BoundUserInterfaceMessage;

    /// <summary>Offer a program to other Synths, or take the offer back.</summary>
    [Serializable, NetSerializable]
    public sealed class WGProgramOfferMessage(string program, bool on) : BoundUserInterfaceMessage
    {
        public readonly string Program = program;
        public readonly bool On = on;
    }

    /// <summary>Ask a Synth for the program it offers.</summary>
    [Serializable, NetSerializable]
    public sealed class WGProgramTakeMessage(NetEntity from) : BoundUserInterfaceMessage
    {
        public readonly NetEntity From = from;
    }

    /// <summary>Stop the copy coming in.</summary>
    [Serializable, NetSerializable]
    public sealed class WGProgramStopMessage : BoundUserInterfaceMessage;
}
