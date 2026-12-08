using Kazo.Jarvis.Kernel.Projects;
using Kazo.Jarvis.Kernel.Tasks;

namespace Kazo.Jarvis.Features.Projects.View;

/// <summary>Where a task of a subject stands (ADR 0026, section 3).</summary>
public enum StepKind
{
    /// <summary>Done: its thread can be read again.</summary>
    Done,

    /// <summary>In progress: always visible.</summary>
    Active,

    /// <summary>Planned: not started yet.</summary>
    Planned,

    /// <summary>Stopped before its end.</summary>
    Stopped,
}

/// <summary>A task of a subject, numbered in the order the tasks were created.</summary>
/// <param name="Number">Its number in the subject, from 1: <c>T1</c>, <c>T2</c>…</param>
/// <param name="Task">The task of the board.</param>
/// <param name="SubTasks">Its sub-tasks, oldest first. Read only: a sub-task has no thread (section 1).</param>
public sealed record TaskStep(int Number, WorkTask Task, IReadOnlyList<WorkTask> SubTasks)
{
    /// <summary>The label written in the thread of the subject.</summary>
    public string Label => "T" + Number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Where the task stands.</summary>
    public StepKind Kind => Task.Status switch
    {
        WorkTaskStatus.Done => StepKind.Done,
        WorkTaskStatus.Abandoned => StepKind.Stopped,
        WorkTaskStatus.Pending => StepKind.Planned,
        _ => StepKind.Active,
    };

    /// <summary>Whether the task, or one of its sub-tasks, waits for the user.</summary>
    public bool Waits => Task.WaitsForHuman || SubTasks.Any(child => child.WaitsForHuman);

    /// <summary>How many sub-tasks are over.</summary>
    public int SubTasksEnded => SubTasks.Count(child => child.Ended);
}

/// <summary>What a line of the thread of a subject tells.</summary>
public enum ThreadLineKind
{
    /// <summary>A task started.</summary>
    Opened,

    /// <summary>A task waits for the user.</summary>
    Waiting,

    /// <summary>A task ended, with its summary.</summary>
    Ended,
}

/// <summary>
/// A line of the thread of a subject. Until the messages of a subject are kept, the thread holds what the board
/// knows: the start and the end of each task (ADR 0026, section 11, point 1).
/// </summary>
/// <param name="At">When it happened.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Step">The task it is about.</param>
public sealed record ThreadLine(DateTimeOffset At, ThreadLineKind Kind, TaskStep Step);

/// <summary>A subject of a project, with its tasks in order.</summary>
/// <param name="Key">Its key in the project.</param>
/// <param name="Name">Its name, or <see langword="null"/> for what has no subject.</param>
/// <param name="Steps">Its tasks, numbered.</param>
public sealed record SubjectBoard(string Key, string? Name, IReadOnlyList<TaskStep> Steps)
{
    /// <summary>When the user made the subject with « + Nouveau sujet »; <see langword="null"/> for a subject that comes from its tasks.</summary>
    public DateTimeOffset? MadeAt { get; init; }

    /// <summary>Whether the user put it in the archives. A subject with a task in progress is never in the archives.</summary>
    public bool Archived { get; init; }

    /// <summary>How many tasks are done or stopped.</summary>
    public int Done => Steps.Count(step => step.Kind is StepKind.Done or StepKind.Stopped);

    /// <summary>How many tasks are in progress.</summary>
    public int Active => Steps.Count(step => step.Kind == StepKind.Active);

    /// <summary>How many tasks are planned.</summary>
    public int Planned => Steps.Count(step => step.Kind == StepKind.Planned);

    /// <summary>Whether every task of the subject is over. A subject the user made stays open while it has no task.</summary>
    public bool Ended => Steps.Count > 0 && Done == Steps.Count;

    /// <summary>How many tasks wait for the user.</summary>
    public int Waiting => Steps.Count(step => step.Waits);

    /// <summary>
    /// The Git branch of the subject, without its prefix: the one its key names in a project (<c>branch:&lt;name&gt;</c>),
    /// else the one all its tasks share; <see langword="null"/> when it has none or several.
    /// </summary>
    public string? Branch
    {
        get
        {
            if (Key.StartsWith(ProjectsOverview.BranchPrefix, StringComparison.Ordinal))
            {
                return Key[ProjectsOverview.BranchPrefix.Length..];
            }

            var topics = Steps.Select(step => step.Task.Topic).Distinct(StringComparer.Ordinal).ToList();
            return topics is [{ } only] && only.StartsWith(ProjectsOverview.BranchPrefix, StringComparison.Ordinal) ? only[ProjectsOverview.BranchPrefix.Length..] : null;
        }
    }

    /// <summary>The last change of one of its tasks.</summary>
    public DateTimeOffset UpdatedAt => Steps.Count == 0 ? MadeAt ?? DateTimeOffset.MinValue : Steps.Max(step => step.Task.UpdatedAt);

    /// <summary>The thread of the subject, oldest line first.</summary>
    public IReadOnlyList<ThreadLine> Lines
    {
        get
        {
            var lines = new List<ThreadLine>();
            foreach (var step in Steps)
            {
                lines.Add(new ThreadLine(step.Task.CreatedAt, ThreadLineKind.Opened, step));
                if (step.Task.Ended)
                {
                    lines.Add(new ThreadLine(step.Task.UpdatedAt, ThreadLineKind.Ended, step));
                }
                else if (step.Task.WaitsForHuman)
                {
                    lines.Add(new ThreadLine(step.Task.UpdatedAt, ThreadLineKind.Waiting, step));
                }
            }

            // A stable sort: at the same instant a task starts before it ends, and T1 comes before T2.
            return [.. lines.OrderBy(line => line.At)];
        }
    }
}

/// <summary>A project as the view shows it.</summary>
/// <param name="Id">Its identifier in the catalog, or <see cref="ProjectsOverview.GeneralId"/>.</param>
/// <param name="Name">Its name; empty for the built-in project.</param>
/// <param name="Folder">Its main folder; <see langword="null"/> for the built-in project.</param>
/// <param name="Subjects">Its subjects: the ones in progress first, then the most recently changed.</param>
public sealed record ProjectBoard(string Id, string Name, string? Folder, IReadOnlyList<SubjectBoard> Subjects)
{
    /// <summary>Whether it is the built-in project of what belongs to no project (ADR 0026, section 6).</summary>
    public bool General => Id == ProjectsOverview.GeneralId;

    /// <summary>How many tasks wait for the user.</summary>
    public int Waiting => Subjects.Sum(subject => subject.Waiting);

    /// <summary>
    /// The Git repository of the project, read by the board from the remote of the folder of its sessions
    /// (<c>host/owner/name</c>, <see cref="TaskKeys.Project"/>): the one most of its tasks work in. Without a session
    /// in a Git folder, <see langword="null"/>. Not shown for the built-in project, whose subjects each have their own.
    /// </summary>
    public string? Repository => General
        ? null
        : Subjects
            .SelectMany(subject => subject.Steps)
            .Select(step => step.Task.Project)
            .Where(ProjectsOverview.IsRepository)
            .GroupBy(key => key, StringComparer.Ordinal)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => group.Key)
            .FirstOrDefault();

    /// <summary>The newest line of all its subjects: the last word of the thread of the project.</summary>
    public (SubjectBoard Subject, ThreadLine Line)? Last =>
        Subjects.SelectMany(subject => subject.Lines.Select(line => (subject, line))).OrderBy(item => item.line.At).Cast<(SubjectBoard, ThreadLine)?>().LastOrDefault();
}

/// <summary>
/// The projects, their subjects and their tasks (ADR 0026), computed from the task board and the catalog of
/// projects. Pure: no clock, no storage.
/// </summary>
/// <param name="Projects">The projects of the catalog, in its order, then the built-in one last.</param>
/// <param name="FoldersWithoutProject">Folders where a session works and that belong to no project (ADR 0025, section 6).</param>
public sealed record ProjectsOverview(IReadOnlyList<ProjectBoard> Projects, IReadOnlyList<string> FoldersWithoutProject)
{
    /// <summary>The identifier of the built-in project.</summary>
    public const string GeneralId = "_general";

    /// <summary>The subject key of the thread of a project (ADR 0026, section 2).</summary>
    public const string ThreadKey = Kazo.Jarvis.Kernel.Conversation.ThreadAddress.ProjectThread;

    /// <summary>The prefix of a subject key made from a branch (<see cref="TaskKeys.Topic"/>).</summary>
    public const string BranchPrefix = "branch:";

    /// <summary>Whether a project key of a task is a Git repository (<c>host/owner/name</c>) rather than the name of a folder.</summary>
    /// <param name="key">A project key.</param>
    /// <returns>Whether it names a repository.</returns>
    public static bool IsRepository(string? key) => key is { Length: > 0 } && key.Contains('/', StringComparison.Ordinal);

    /// <summary>
    /// The name shown for a repository: <c>owner/name</c> on GitHub (as on the mock-up, « Kazo-ca/Jarvis »), the whole
    /// key elsewhere.
    /// </summary>
    /// <param name="repository">A repository key.</param>
    /// <returns>The name.</returns>
    public static string RepositoryName(string repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        const string GitHub = "github.com/";
        return repository.StartsWith(GitHub, StringComparison.OrdinalIgnoreCase) ? repository[GitHub.Length..] : repository;
    }

    /// <summary>How many tasks wait for the user, all projects together.</summary>
    public int Waiting => Projects.Sum(project => project.Waiting);

    /// <summary>The tasks that wait for the user, the longest wait first.</summary>
    public IReadOnlyList<(ProjectBoard Project, SubjectBoard Subject, TaskStep Step)> Attention =>
        [.. Projects
            .SelectMany(project => project.Subjects.SelectMany(subject => subject.Steps.Where(step => step.Waits).Select(step => (project, subject, step))))
            .OrderBy(item => item.step.Task.UpdatedAt)];

    /// <summary>The built-in project.</summary>
    public ProjectBoard General => Projects[^1];

    /// <summary>Finds a project.</summary>
    /// <param name="id">Its identifier.</param>
    /// <returns>The project, or <see langword="null"/>.</returns>
    public ProjectBoard? Find(string? id) => Projects.FirstOrDefault(project => project.Id == id);

    /// <summary>Reads the board.</summary>
    /// <param name="tasks">The tasks of the board.</param>
    /// <param name="catalog">The projects, when the host has them.</param>
    /// <param name="subjects">The subjects the user made (ADR 0026, section 11, point 2); those of a project that is gone are left out.</param>
    /// <param name="marks">What the user changed about subjects: a name, the archives.</param>
    /// <returns>What the view shows.</returns>
    public static ProjectsOverview From(IReadOnlyList<WorkTask> tasks, IProjectCatalog? catalog, IReadOnlyList<UserSubject>? subjects = null, IReadOnlyList<SubjectMark>? marks = null)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        var children = tasks.Where(task => task.ParentId is not null).ToLookup(task => task.ParentId!);
        var known = tasks.Select(task => task.Id).ToHashSet(StringComparer.Ordinal);
        var definitions = catalog?.Projects ?? [];
        var byProject = definitions.ToDictionary(project => project.Id, _ => new List<WorkTask>(), StringComparer.Ordinal);
        var general = new List<WorkTask>();
        var without = new List<string>();
        foreach (var task in tasks)
        {
            // A sub-task follows its task; one whose task is gone is shown as a task.
            if (task.ParentId is { } parent && known.Contains(parent))
            {
                continue;
            }

            if (catalog?.OwnerOf(task.Folder) is { } owner && byProject.TryGetValue(owner.Id, out var mine))
            {
                mine.Add(task);
                continue;
            }

            general.Add(task);
            if (!task.Ended && task.Folder is { } folder && catalog?.IsWithoutProject(folder) == true
                && !without.Contains(folder, StringComparer.OrdinalIgnoreCase))
            {
                without.Add(folder);
            }
        }

        var projects = definitions
            .Select(project => new ProjectBoard(project.Id, project.Name, project.Folder, Marked(Subjects(byProject[project.Id], children, task => task.Topic, Made(subjects, project.Id)), marks, project.Id)))
            // Outside a project, the folder or the repository of a task is the closest thing to a subject.
            .Append(new ProjectBoard(GeneralId, string.Empty, null, Marked(Subjects(general, children, GeneralKey, Made(subjects, GeneralId)), marks, GeneralId)))
            .ToList();
        return new ProjectsOverview(projects, without);
    }

    /// <summary>The subject of a task in the built-in project: its folder or its repository, else its own subject.</summary>
    /// <param name="task">The task.</param>
    /// <returns>The key of the subject.</returns>
    public static string GeneralKey(WorkTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return task.Project == TaskKeys.Inbox ? task.Topic : task.Project;
    }

    // The name the user gave wins; the archives come last. A subject that works again leaves the archives by itself.
    private static List<SubjectBoard> Marked(List<SubjectBoard> subjects, IReadOnlyList<SubjectMark>? marks, string project)
    {
        var mine = (marks ?? []).Where(mark => mark.Project == project).ToList();
        return mine.Count == 0
            ? subjects
            : [.. subjects
                .Select(subject => mine.FirstOrDefault(mark => mark.Key == subject.Key) is { } mark
                    ? subject with { Name = mark.Name ?? subject.Name, Archived = mark.Archived && subject.Active == 0 }
                    : subject)
                .OrderBy(subject => subject.Archived)];
    }

    private static List<UserSubject> Made(IReadOnlyList<UserSubject>? subjects, string project) =>
        [.. (subjects ?? []).Where(subject => subject.Project == project)];

    private static List<SubjectBoard> Subjects(List<WorkTask> tasks, ILookup<string, WorkTask> children, Func<WorkTask, string> key, List<UserSubject> made) =>
        [.. tasks
            .GroupBy(key, StringComparer.Ordinal)
            .Select(group => new SubjectBoard(
                group.Key,
                made.FirstOrDefault(subject => subject.Key == group.Key)?.Name ?? Name(group.Key),
                [.. group
                    .OrderBy(task => task.CreatedAt)
                    .ThenBy(task => task.Id, StringComparer.Ordinal)
                    .Select((task, index) => new TaskStep(index + 1, task, [.. children[task.Id].OrderBy(child => child.CreatedAt)]))])
                {
                    MadeAt = made.FirstOrDefault(subject => subject.Key == group.Key)?.MadeAt,
                })
            // A subject the user made is shown before it has a task.
            .Concat(made
                .Where(subject => !tasks.Any(task => key(task) == subject.Key))
                .Select(subject => new SubjectBoard(subject.Key, subject.Name, []) { MadeAt = subject.MadeAt }))
            .OrderBy(subject => subject.Ended)
            .ThenByDescending(subject => subject.UpdatedAt)];

    private static string? Name(string key)
    {
        if (key == TaskKeys.Inbox)
        {
            return null;
        }

        return key.StartsWith(BranchPrefix, StringComparison.Ordinal) ? key[BranchPrefix.Length..] : TaskKeys.ProjectName(key);
    }
}
