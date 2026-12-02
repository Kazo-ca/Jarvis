namespace Kazo.Jarvis.Kernel.Desktop;

/// <summary>
/// Lets a view show the orb inside itself (ADR 0031, section 3): while the orb is held, the host does not show
/// its floating orb, so that only one orb is on the screen. Holding does not change what the user chose
/// (<see cref="IOrbWindow.IsVisible"/> and its setting): when the last hold is released, the floating orb is
/// shown again if the user had not hidden it. Callable from any thread.
/// </summary>
public interface IOrbDock
{
    /// <summary>Whether a view holds the orb.</summary>
    bool Held { get; }

    /// <summary>Holds the orb until the returned object is disposed. Several holds may overlap.</summary>
    /// <returns>The hold; disposing it twice does nothing.</returns>
    IDisposable Hold();
}

/// <summary>
/// The component that draws the orb as the hosts show it, declared by the orb slice so that another slice can
/// show it without referencing that slice (ADR 0002; ADR 0031, section 3). The kernel names it as a
/// <see cref="Type"/> only, as it does for <see cref="DialogRequest"/>.
/// </summary>
/// <param name="Component">The Razor component type; it takes no required parameter.</param>
public sealed record OrbFace(Type Component);
