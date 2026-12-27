namespace Content.Shared._WG.CyborgModules;

/// <summary>Whether a bought module goes into a cyborg type, or why not.</summary>
public enum WGCyborgModuleFit : byte
{
    Fits,

    /// <summary>The type can't take this kind of module.</summary>
    WrongType,

    /// <summary>The type starts with it.</summary>
    Standard,

    /// <summary>It does the job of another module in the cyborg, and the game refuses both together.</summary>
    Duplicate,

    /// <summary>The modules ahead of it take every spare slot.</summary>
    NoSlot,
}
