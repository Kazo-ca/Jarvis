namespace Kazo.Jarvis.Features.Projects.View;

/// <summary>
/// What the user changed about a subject (ADR 0026, section 11): the name he gave it, and whether he put it in
/// the archives. It applies to any subject, the ones that come from a branch as the ones he made.
/// </summary>
public sealed record SubjectMark
{
    /// <summary>The identifier of its project, or the one of the built-in project.</summary>
    public string Project { get; init; } = string.Empty;

    /// <summary>The key of the subject in the project.</summary>
    public string Key { get; init; } = string.Empty;

    /// <summary>The name the user gave it, or <see langword="null"/> for its own name.</summary>
    public string? Name { get; init; }

    /// <summary>Whether the user put it in the archives.</summary>
    public bool Archived { get; init; }
}

/// <summary>The changes the view makes to the marks. Pure: each one gives the options to write, or nothing.</summary>
public static class SubjectMarks
{
    /// <summary>Renames a subject. An empty name gives it back its own name.</summary>
    /// <param name="options">The options.</param>
    /// <param name="project">The project.</param>
    /// <param name="key">The subject.</param>
    /// <param name="name">The name the user wrote.</param>
    /// <returns>The options to write, or <see langword="null"/> when the name is too long.</returns>
    public static ProjectsViewOptions? Rename(ProjectsViewOptions options, string project, string key, string? name)
    {
        ArgumentNullException.ThrowIfNull(options);
        var clean = (name ?? string.Empty).Trim();
        return clean.Length > ProjectsViewOptions.MostNameCharacters
            ? null
            : With(options, project, key, mark => mark with { Name = clean.Length == 0 ? null : clean });
    }

    /// <summary>Puts a subject in the archives, or takes it back.</summary>
    /// <param name="options">The options.</param>
    /// <param name="project">The project.</param>
    /// <param name="key">The subject.</param>
    /// <param name="archived">Whether it goes to the archives.</param>
    /// <returns>The options to write.</returns>
    public static ProjectsViewOptions Archive(ProjectsViewOptions options, string project, string key, bool archived)
    {
        ArgumentNullException.ThrowIfNull(options);
        return With(options, project, key, mark => mark with { Archived = archived });
    }

    /// <summary>Removes a subject the user made, with its mark. The tasks of a subject are never removed from here.</summary>
    /// <param name="options">The options.</param>
    /// <param name="project">The project.</param>
    /// <param name="key">The subject.</param>
    /// <returns>The options to write.</returns>
    public static ProjectsViewOptions Remove(ProjectsViewOptions options, string project, string key)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options with
        {
            Subjects = [.. options.Subjects.Where(subject => !(subject.Project == project && subject.Key == key))],
            Marks = [.. options.Marks.Where(mark => !(mark.Project == project && mark.Key == key))],
        };
    }

    // A mark that says nothing any more is dropped, so the list holds only what the user changed.
    private static ProjectsViewOptions With(ProjectsViewOptions options, string project, string key, Func<SubjectMark, SubjectMark> change)
    {
        var current = options.Marks.FirstOrDefault(mark => mark.Project == project && mark.Key == key) ?? new SubjectMark { Project = project, Key = key };
        var changed = change(current);
        var others = options.Marks.Where(mark => !(mark.Project == project && mark.Key == key));
        return options with { Marks = changed.Name is null && !changed.Archived ? [.. others] : [.. others, changed] };
    }
}
