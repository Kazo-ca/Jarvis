using Kazo.Jarvis.Kernel.Conversation;
using Kazo.Jarvis.Kernel.Projects;
using Kazo.Jarvis.Kernel.Settings;
using Kazo.Jarvis.Kernel.Tasks;

namespace Kazo.Jarvis.Features.Projects.View;

/// <summary>
/// Which task « pour la tâche 3 » names in a subject (ADR 0026, section 4): the same numbers as the band of the
/// view, computed from the board when asked.
/// </summary>
public sealed class SubjectTasks : ISubjectTasks
{
    private readonly ITaskBoard board;
    private readonly IProjectCatalog? catalog;
    private readonly ISettingsStore? settings;

    /// <summary>Creates the reader.</summary>
    /// <param name="board">The tasks.</param>
    /// <param name="catalog">The projects, when the host has them.</param>
    /// <param name="settings">The settings, for the subjects the user made.</param>
    public SubjectTasks(ITaskBoard board, IProjectCatalog? catalog = null, ISettingsStore? settings = null)
    {
        ArgumentNullException.ThrowIfNull(board);
        this.board = board;
        this.catalog = catalog;
        this.settings = settings;
    }

    /// <inheritdoc />
    public ThreadAddress? Find(ThreadAddress thread, int number)
    {
        ArgumentNullException.ThrowIfNull(thread);
        var overview = ProjectsOverview.From(board.Tasks, catalog, settings?.Read(ProjectsViewOptions.Section).Subjects, settings?.Read(ProjectsViewOptions.Section).Marks);
        var step = overview.Find(thread.Project)?.Subjects.FirstOrDefault(subject => subject.Key == thread.Subject)?.Steps.FirstOrDefault(step => step.Number == number);
        return step is null ? null : thread with { Task = step.Task.Id, TaskLabel = step.Label, TaskTitle = step.Task.Title };
    }
}
