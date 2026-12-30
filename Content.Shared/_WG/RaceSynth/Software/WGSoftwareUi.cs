using Content.Shared._WG.RaceSynth.Software;
using Content.Shared.Actions;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSynth
{
    public sealed partial class WGSynthPanelState
    {
        /// <summary>The core's memory; null for a body that runs no programs.</summary>
        public WGSoftwareEntry? Software;
    }
}

namespace Content.Shared._WG.RaceSynth.Software
{
    [Serializable, NetSerializable]
    public enum WGProgramsUiKey : byte
    {
        Key,
    }

    /// <summary>The body's own action: open the program window.</summary>
    public sealed partial class WGOpenProgramsActionEvent : InstantActionEvent;

    /// <summary>The program window of a body without a chassis panel.</summary>
    [Serializable, NetSerializable]
    public sealed class WGProgramsState(WGSoftwareEntry software) : BoundUserInterfaceState
    {
        public readonly WGSoftwareEntry Software = software;
    }

    /// <summary>The core's memory and library.</summary>
    [Serializable, NetSerializable]
    public sealed class WGSoftwareEntry
    {
        public int Blocks;
        public int Used;

        /// <summary>Whether programs are paid for in hunger.</summary>
        public bool Flesh;

        /// <summary>Whether the body has the Trinary channel, which copies go over.</summary>
        public bool Linked;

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

        /// <summary>Whether others can ask for it.</summary>
        public bool Offered;

        /// <summary>Why this body can't run it at all, in a word or two and in a sentence. Empty when it can.</summary>
        public string Refusal = string.Empty;
        public string RefusalTip = string.Empty;
    }

    /// <summary>A program someone else offers over Trinary.</summary>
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

    /// <summary>Offer a program to the others, or take the offer back.</summary>
    [Serializable, NetSerializable]
    public sealed class WGProgramOfferMessage(string program, bool on) : BoundUserInterfaceMessage
    {
        public readonly string Program = program;
        public readonly bool On = on;
    }

    /// <summary>Ask someone for the program they offer.</summary>
    [Serializable, NetSerializable]
    public sealed class WGProgramTakeMessage(NetEntity from) : BoundUserInterfaceMessage
    {
        public readonly NetEntity From = from;
    }

    /// <summary>Stop the copy coming in.</summary>
    [Serializable, NetSerializable]
    public sealed class WGProgramStopMessage : BoundUserInterfaceMessage;
}
