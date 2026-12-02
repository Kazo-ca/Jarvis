using Kazo.Jarvis.Features.Projects.View;
using Kazo.Jarvis.Kernel.Conversation;
using Kazo.Jarvis.Kernel.Projects;
using Kazo.Jarvis.Kernel.Tasks;

namespace Kazo.Jarvis.Tests.Unit.Features.Projects;

/// <summary>Which task « pour la tâche 3 » names in a subject (work item stage2/32-speak-in-thread; ADR 0026, section 4).</summary>
[TestFixture]
public sealed class SubjectTasksTests
{
    private const string Os = @"C:\dev\Os";

    [Test]
    public void The_number_said_is_the_number_the_band_of_the_subject_shows()
    {
        var tasks = new SubjectTasks(
            new Board(
                ProjectsOverviewTests.Task("b", "Écrire le pilote", WorkTaskStatus.Working, 1, 3, topic: "branch:pilote-reseau", folder: Os),
                ProjectsOverviewTests.Task("a", "Lire la doc", WorkTaskStatus.Done, 0, 1, topic: "branch:pilote-reseau", folder: Os),
                ProjectsOverviewTests.Task("z", "Autre sujet", WorkTaskStatus.Working, 0, 1, topic: "branch:autre", folder: Os)),
            new ProjectsOverviewTests.Catalog(new ProjectDefinition("kazo-os", "Kazo OS", Os)));
        var thread = new ThreadAddress("kazo-os", "branch:pilote-reseau") { Agent = "web" };

        var found = tasks.Find(thread, 2);

        Assert.Multiple(() =>
        {
            Assert.That(found, Is.EqualTo(thread with { Task = "b", TaskLabel = "T2", TaskTitle = "Écrire le pilote" }), "The agent chosen in the thread stays.");
            Assert.That(tasks.Find(thread, 3), Is.Null, "The subject has two tasks.");
            Assert.That(tasks.Find(new ThreadAddress("parti", "branch:pilote-reseau"), 1), Is.Null);
            Assert.That(tasks.Find(new ThreadAddress("kazo-os", "branch:parti"), 1), Is.Null);
        });
    }

    private sealed class Board(params WorkTask[] tasks) : ITaskBoard
    {
        public event Action? Changed
        {
            add { }
            remove { }
        }

        public IReadOnlyList<WorkTask> Tasks => tasks;

        public WorkTask? Find(string id) => tasks.FirstOrDefault(task => task.Id == id);

        public WorkTask? FindBySession(string account, string session) => null;

        public ValueTask<WorkTask> CreateAsync(NewWorkTask task, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<WorkTask?> ChangeAsync(string id, TaskChange change, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<int> RemoveEndedAsync(DateTimeOffset before, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
