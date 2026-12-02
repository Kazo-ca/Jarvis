using Kazo.Jarvis.Kernel.Messages.Desktop;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Kazo.Jarvis.Features.Projects.View;

/// <summary>
/// The projects view (ADR 0026): the projects, their subjects and their tasks over the whole screen, opened by a
/// double click on the orb. It reads the task board and the catalog of projects through the kernel.
/// </summary>
public static class ProjectsViewSlice
{
    /// <summary>Key of the page in the settings window.</summary>
    public const string PageKey = "Projects.View";

    /// <summary>Registers the slice. A host with no window service must not call it: the orb then has no double click.</summary>
    /// <param name="services">The services of the host.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddProjectsViewSlice(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ProjectsViewState>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<ProjectsViewRequested>, ProjectsViewOpener>());
        // « Pour la tâche 3 » said in a thread: the conversation asks which task that is.
        services.TryAddSingleton<Kazo.Jarvis.Kernel.Conversation.ISubjectTasks>(provider => new SubjectTasks(
            provider.GetRequiredService<Kazo.Jarvis.Kernel.Tasks.ITaskBoard>(),
            provider.GetService<Kazo.Jarvis.Kernel.Projects.IProjectCatalog>(),
            provider.GetService<ISettingsStore>()));
        if (!services.Any(known => known.ServiceType == typeof(KeptMessages)))
        {
            // The messages written while Jarvis is busy: sent when it is back at rest.
            services.AddSingleton<KeptMessages>();
            services.AddSingleton<IEventHandler<Kazo.Jarvis.Kernel.Messages.Assistant.AssistantStateChanged>>(provider => provider.GetRequiredService<KeptMessages>());
            services.AddSingleton<IEventHandler<Kazo.Jarvis.Kernel.Messages.Assistant.TurnStarted>>(provider => provider.GetRequiredService<KeptMessages>());
        }

        if (!services.Any(known => known.ImplementationInstance is SettingsPage { Key: PageKey }))
        {
            // Right after the « Projets » page (18): when Jarvis offers to make a project of a subject.
            services.AddSingleton(new SettingsPage(PageKey, typeof(ProjectsViewPage), typeof(ProjectsViewPage), "Title", Order: 19));
        }

        return services;
    }
}
