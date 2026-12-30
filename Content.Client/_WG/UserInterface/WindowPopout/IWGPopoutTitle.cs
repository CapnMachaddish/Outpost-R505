namespace Content.Client._WG.UserInterface.WindowPopout;

/// <summary>A window with a title bar of its own that says what its OS window is called when it is popped out.</summary>
public interface IWGPopoutTitle
{
    string PopoutTitle { get; }
}
