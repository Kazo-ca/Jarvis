using Kazo.Jarvis.Kernel.Desktop;
using Kazo.Jarvis.Kernel.Messages.Desktop;
using Kazo.Jarvis.Kernel.Messaging;
using Microsoft.Extensions.Localization;

namespace Kazo.Jarvis.Features.Projects.View;

/// <summary>
/// Answers the double click on the orb (ADR 0027): opens the projects view over the whole screen, where the user
/// left it (ADR 0026, section 8). When the view is already on the screen and shows the orb itself, the double
/// click came from that orb: the gesture that opens the view closes it (ADR 0031, section 3).
/// </summary>
public sealed class ProjectsViewOpener : IEventHandler<ProjectsViewRequested>
{
    /// <summary>The key of the window: one view at most.</summary>
    public const string DialogKey = "Projects.View";

    private readonly IDialogService dialogs;
    private readonly IStringLocalizer<ProjectsView> texts;
    private readonly IWindowFrame? frame;
    private readonly bool docked;

    /// <summary>Creates the opener.</summary>
    /// <param name="dialogs">The windows of the host.</param>
    /// <param name="texts">The title of the window.</param>
    /// <param name="services">The optional services of the host: the frame of the window, the orb shown in the view.</param>
    public ProjectsViewOpener(IDialogService dialogs, IStringLocalizer<ProjectsView> texts, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        this.dialogs = dialogs;
        this.texts = texts;
        frame = (IWindowFrame?)services.GetService(typeof(IWindowFrame));
        docked = services.GetService(typeof(IOrbDock)) is not null && services.GetService(typeof(OrbFace)) is not null;
    }

    /// <inheritdoc />
    public ValueTask HandleAsync(ProjectsViewRequested message, CancellationToken cancellationToken)
    {
        if (docked && dialogs.IsOpen(DialogKey) && frame?.IsMinimized(DialogKey) != true)
        {
            dialogs.Close(DialogKey);
            return ValueTask.CompletedTask;
        }

        dialogs.Open(new DialogRequest(DialogKey, typeof(ProjectsView), texts["WindowTitle"]) { Maximized = true, OwnFrame = true });
        return ValueTask.CompletedTask;
    }
}
