using Content.Shared._WG.RaceSynth.Workshop;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSynth
{
    public sealed partial class WGSynthPanelState
    {
        /// <summary>The converter; null when it is missing.</summary>
        public WGConverterEntry? Converter;
    }
}

namespace Content.Shared._WG.RaceSynth.Workshop
{
    /// <summary>The converter on the panel.</summary>
    [Serializable, NetSerializable]
    public sealed class WGConverterEntry
    {
        /// <summary>What it can hold, as (display name, amount) for each material it keeps.</summary>
        public List<WGConverterMaterial> Stock = new();

        public int MaxStock;
        public List<WGConverterPattern> Patterns = new();
        public int MaxPatterns;

        /// <summary>Charge one print takes.</summary>
        public float PrintCharge;

        /// <summary>What is printing, by name, or empty.</summary>
        public string Printing = string.Empty;

        /// <summary>Seconds until it is done.</summary>
        public float Remaining;
    }

    /// <summary>An amount of one material, named for display.</summary>
    [Serializable, NetSerializable]
    public sealed class WGConverterMaterial
    {
        public string Name = string.Empty;
        public int Amount;
    }

    /// <summary>One learned pattern.</summary>
    [Serializable, NetSerializable]
    public sealed class WGConverterPattern
    {
        public string Recipe = string.Empty;
        public string Name = string.Empty;
        public List<WGConverterMaterial> Cost = new();

        /// <summary>Seconds a print takes.</summary>
        public float Seconds;

        /// <summary>There is enough in store.</summary>
        public bool CanPrint;
    }

    /// <summary>Print a learned pattern. Only the Synth itself can, as with the other two.</summary>
    [Serializable, NetSerializable]
    public sealed class WGConverterPrintMessage(string recipe) : BoundUserInterfaceMessage
    {
        public readonly string Recipe = recipe;
    }

    /// <summary>Forget a pattern to make room for another.</summary>
    [Serializable, NetSerializable]
    public sealed class WGConverterForgetMessage(string recipe) : BoundUserInterfaceMessage
    {
        public readonly string Recipe = recipe;
    }

    /// <summary>Tip every whole sheet out of the store.</summary>
    [Serializable, NetSerializable]
    public sealed class WGConverterEmptyMessage : BoundUserInterfaceMessage;
}
