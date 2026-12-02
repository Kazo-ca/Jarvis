using Kazo.Jarvis.Kernel.Desktop;

namespace Kazo.Jarvis.Windows.Desktop;

/// <summary>
/// <see cref="IUserActivity"/> of the Windows host (ADR 0030, section 3): the last keyboard or mouse input of the
/// session, read from Windows (<c>GetLastInputInfo</c>) each time it is asked.
/// </summary>
internal sealed class SystemUserActivity : IUserActivity
{
    /// <inheritdoc />
    public TimeSpan SinceLastInput() => NativeMethods.SinceLastInput() ?? TimeSpan.MaxValue;
}
