using Kazo.Jarvis.Features.Projects.View;

namespace Kazo.Jarvis.Tests.Unit.Features.Projects;

/// <summary>The settings of the projects view (ADR 0026, section 11, point 3): the thresholds have limits.</summary>
[TestFixture]
public sealed class ProjectsViewOptionsTests
{
    [Test]
    public void The_defaults_are_those_of_the_decision_and_are_valid()
    {
        var options = new ProjectsViewOptions();

        Assert.Multiple(() =>
        {
            Assert.That((options.OfferTasks, options.OfferMessages, options.OfferDays, options.LaterDays), Is.EqualTo((4, 30, 7, 7)));
            Assert.That(ProjectsViewOptions.Section.Validate(options), Is.Empty);
        });
    }

    [TestCase(0, 30, 7, 7)]
    [TestCase(1001, 30, 7, 7)]
    [TestCase(4, 0, 7, 7)]
    [TestCase(4, 10001, 7, 7)]
    [TestCase(4, 30, 0, 7)]
    [TestCase(4, 30, 366, 7)]
    [TestCase(4, 30, 7, 0)]
    [TestCase(4, 30, 7, 366)]
    public void A_threshold_out_of_range_is_refused(int tasks, int messages, int days, int later)
    {
        var options = new ProjectsViewOptions { OfferTasks = tasks, OfferMessages = messages, OfferDays = days, LaterDays = later };

        Assert.That(ProjectsViewOptions.Section.Validate(options), Is.Not.Empty);
    }
}
