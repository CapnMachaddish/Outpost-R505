using System.Numerics;

namespace Content.Client._WG.PdaUi;

/// <summary>A program's UI that needs a larger PDA window than the default while it is shown.</summary>
public interface IPdaProgramSize
{
    /// <summary>The window size the program asks for, in virtual pixels; the window grows to it but never shrinks for it.</summary>
    Vector2 WindowSize { get; }
}
