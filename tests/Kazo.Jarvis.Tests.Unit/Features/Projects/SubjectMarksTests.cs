using Kazo.Jarvis.Features.Projects.View;
using Kazo.Jarvis.Kernel.Projects;
using Kazo.Jarvis.Kernel.Tasks;

namespace Kazo.Jarvis.Tests.Unit.Features.Projects;

/// <summary>Renaming, archiving and removing a subject (work item stage2/33-project-thread-and-archives; ADR 0026, section 11).</summary>
[TestFixture]
public sealed class SubjectMarksTests
{
    private const string Jarvis = @"C:\dev\Kazo.Jarvis";
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public void A_name_the_user_gives_is_kept_and_an_empty_one_gives_the_subject_its_own_name_back()
    {
        var options = new ProjectsViewOptions();

        var renamed = SubjectMarks.Rename(options, "kazo-jarvis", "branch:vue-projets", "  Vue des projets ")!;
        var back = SubjectMarks.Rename(renamed, "kazo-jarvis", "branch:vue-projets", "  ")!;

        Assert.Multiple(() =>
        {
            Assert.That(renamed.Marks, Is.EqualTo(new[] { new SubjectMark { Project = "kazo-jarvis", Key = "branch:vue-projets", Name = "Vue des projets" } }));
            Assert.That(back.Marks, Is.Empty, "A mark that says nothing is dropped.");
            Assert.That(SubjectMarks.Rename(options, "kazo-jarvis", "branch:vue-projets", new string('a', 61)), Is.Null);
            Assert.That(ProjectsViewOptions.Section.Validate(renamed), Is.Empty);
        });
    }

    [Test]
    public void The_archives_keep_the_name_and_removing_a_subject_takes_its_mark_with_it()
    {
        var made = new UserSubject { Project = "kazo-jarvis", Key = "subject:menu", Name = "Menu", MadeAt = Now };
        var options = new ProjectsViewOptions { Subjects = [made] };

        var archived = SubjectMarks.Archive(SubjectMarks.Rename(options, "kazo-jarvis", "subject:menu", "Carte")!, "kazo-jarvis", "subject:menu", true);
        var restored = SubjectMarks.Archive(archived, "kazo-jarvis", "subject:menu", false);
        var removed = SubjectMarks.Remove(archived, "kazo-jarvis", "subject:menu");

        Assert.Multiple(() =>
        {
            Assert.That(archived.Marks.Single(), Is.EqualTo(new SubjectMark { Project = "kazo-jarvis", Key = "subject:menu", Name = "Carte", Archived = true }));
            Assert.That(restored.Marks.Single(), Is.EqualTo(new SubjectMark { Project = "kazo-jarvis", Key = "subject:menu", Name = "Carte" }));
            Assert.That((removed.Subjects.Count, removed.Marks.Count), Is.EqualTo((0, 0)));
        });
    }

    [Test]
    public void The_view_shows_the_name_given_puts_the_archives_last_and_a_subject_that_works_is_never_archived()
    {
        var catalog = new ProjectsOverviewTests.Catalog(new ProjectDefinition("kazo-jarvis", "Kazo.Jarvis", Jarvis));
        SubjectMark[] marks =
        [
            new() { Project = "kazo-jarvis", Key = "branch:fini", Name = "Terminé", Archived = true },
            new() { Project = "kazo-jarvis", Key = "branch:en-cours", Archived = true },
            new() { Project = "autre", Key = "branch:ouvert", Name = "Pas ici", Archived = true },
        ];

        var overview = ProjectsOverview.From(
        [
            ProjectsOverviewTests.Task("a", "Fait", WorkTaskStatus.Done, 0, 9, topic: "branch:fini", folder: Jarvis),
            ProjectsOverviewTests.Task("b", "Tourne", WorkTaskStatus.Working, 1, 3, topic: "branch:en-cours", folder: Jarvis),
            ProjectsOverviewTests.Task("c", "Fait aussi", WorkTaskStatus.Done, 2, 4, topic: "branch:ouvert", folder: Jarvis),
        ], catalog, marks: marks);

        Assert.That(
            overview.Find("kazo-jarvis")!.Subjects.Select(subject => (subject.Key, subject.Name, subject.Archived)),
            Is.EqualTo(new[] { ("branch:en-cours", "en-cours", false), ("branch:ouvert", "ouvert", false), ("branch:fini", "Terminé", true) }));
    }

    [Test]
    public void Marks_with_no_subject_twice_the_same_or_a_name_too_long_are_refused()
    {
        var twice = new SubjectMark { Project = "p", Key = "k", Archived = true };

        Assert.Multiple(() =>
        {
            Assert.That(ProjectsViewOptions.Section.Validate(new ProjectsViewOptions { Marks = [twice, twice] }), Is.Not.Empty);
            Assert.That(ProjectsViewOptions.Section.Validate(new ProjectsViewOptions { Marks = [new SubjectMark { Project = "p", Archived = true }] }), Is.Not.Empty);
            Assert.That(ProjectsViewOptions.Section.Validate(new ProjectsViewOptions { Marks = [twice with { Name = new string('a', 61) }] }), Is.Not.Empty);
        });
    }
}
