namespace Kazo.Jarvis.Kernel.Desktop;

/// <summary>
/// When the user last used the PC (ADR 0030, section 3): the keyboard or the mouse. The phone notifies only after a
/// while without activity at the PC. The Windows host reads it from Windows; the Web host simulates it.
/// </summary>
public interface IUserActivity
{
    /// <summary>The time since the last input at the PC.</summary>
    /// <returns>The time; <see cref="TimeSpan.MaxValue"/> when it cannot be known.</returns>
    TimeSpan SinceLastInput();
}
