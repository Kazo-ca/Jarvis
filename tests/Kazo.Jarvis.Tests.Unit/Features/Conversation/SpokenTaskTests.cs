using Kazo.Jarvis.Features.Conversation.Dialogue;

namespace Kazo.Jarvis.Tests.Unit.Features.Conversation;

/// <summary>« Pour la tâche 3, … » said in a thread (ADR 0026, section 4): the task named, and the rest.</summary>
[TestFixture]
public sealed class SpokenTaskTests
{
    [TestCase("Pour la tâche 3, oui on fait comme ça.", 3, "oui on fait comme ça.")]
    [TestCase("pour la tache trois oui", 3, "oui")]
    [TestCase("À la tâche numéro 12 : relance les tests", 12, "relance les tests")]
    [TestCase("  Pour la tâche une. Arrête.", 1, "Arrête.")]
    [TestCase("For task 2, go on", 2, "go on")]
    [TestCase("To the task number ten: stop", 10, "stop")]
    public void A_sentence_that_begins_by_naming_a_task_gives_its_number_and_the_rest(string heard, int number, string text)
    {
        Assert.That(SpokenTask.Parse(heard), Is.EqualTo(new SpokenTask(number, text)));
    }

    [TestCase("Quelle heure est-il ?")]
    [TestCase("Pour la tâche 3")]
    [TestCase("Pour la tâche suivante, on verra")]
    [TestCase("Pour la tâche 0, rien")]
    [TestCase("Il reste quoi pour la tâche 3, au juste ?")]
    [TestCase("")]
    [TestCase(null)]
    public void Anything_else_names_no_task(string? heard)
    {
        Assert.That(SpokenTask.Parse(heard), Is.Null);
    }
}
