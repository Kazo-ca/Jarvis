namespace Kazo.Jarvis.Kernel.Conversation;

/// <summary>
/// The numbered tasks of a subject (ADR 0026, section 3), for who hears « pour la tâche 3 » and must know which
/// task that is (section 4). Given by the slice that shows the subjects; the conversation does not reference it.
/// </summary>
public interface ISubjectTasks
{
    /// <summary>Finds the task a number names in the subject of a thread.</summary>
    /// <param name="thread">The thread of the subject.</param>
    /// <param name="number">The number said: 3 for <c>T3</c>.</param>
    /// <returns>The same address with the task, its label and its title; <see langword="null"/> when the subject has no such task.</returns>
    ThreadAddress? Find(ThreadAddress thread, int number);
}
