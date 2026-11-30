using System.Text.RegularExpressions;

namespace Kazo.Jarvis.Tests.Unit.Architecture;

/// <summary>
/// The phone uses the display components of Features, never their wired views (ADR 0028, section 1): a display
/// component takes parameters, texts and <c>IJSRuntime</c> only, since the services of the PC are not on the phone.
/// Adding a component to <see cref="DisplayComponents"/> is a review point: check it injects nothing else.
/// </summary>
[TestFixture]
public sealed partial class PhoneDisplayComponentsTests
{
    private const string MobileUi = "Kazo.Jarvis.Mobile.UI";

    /// <summary>The Features components the phone may use, by namespace, with their sources under Features.</summary>
    private static readonly Dictionary<string, string[]> DisplayComponents = new()
    {
        ["Kazo.Jarvis.Features.Assistant.Orb"] =
        [
            "Assistant/Orb/Orb.razor",
            "Assistant/Orb/OrbLight.razor",
            "Assistant/Orb/OrbHighQuality.razor",
            "Assistant/Orb/OrbDrawing.cs",
        ],

        // The texts in the language of the assistant (AddJarvisShared, ADR 0008), for the MAUI host; no component.
        ["Kazo.Jarvis.Features.Shared"] = [],
    };

    /// <summary>What a display component may inject.</summary>
    private static readonly string[] AllowedInjections = ["IStringLocalizer", "IJSRuntime"];

    [Test]
    public void The_phone_uses_only_the_namespaces_of_display_components()
    {
        var used = PhoneSources()
            .SelectMany(file => FeaturesNamespace().Matches(File.ReadAllText(file)).Select(match => (file, name: match.Value)))
            .Where(item => !DisplayComponents.ContainsKey(item.name))
            .Select(item => $"{RepositoryLayout.Relative(item.file)}: {item.name}");

        Assert.That(used, Is.Empty, "The phone reaches Features only for its display components (ADR 0028, section 1).");
    }

    [Test]
    public void The_phone_never_shows_a_wired_view_of_those_namespaces()
    {
        var allowed = DisplayComponents.Values.SelectMany(files => files).Select(Path.GetFileNameWithoutExtension).ToHashSet();
        var others = DisplayComponents.Values.SelectMany(files => files)
            .Select(file => Path.GetDirectoryName(Path.Combine(FeaturesFolder, file))!)
            .Distinct()
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.razor"))
            .Select(Path.GetFileNameWithoutExtension)
            .Where(name => !allowed.Contains(name))
            .ToArray();

        var offenders = PhoneSources()
            .Where(file => file.EndsWith(".razor", StringComparison.Ordinal))
            .SelectMany(file => others.Where(name => File.ReadAllText(file).Contains("<" + name, StringComparison.Ordinal))
                .Select(name => $"{RepositoryLayout.Relative(file)}: <{name}>"));

        Assert.That(offenders, Is.Empty, "A wired view needs the services of the PC: the phone builds its own (ADR 0028, section 1).");
    }

    [Test]
    public void Display_components_inject_no_service_of_the_PC()
    {
        var offenders = DisplayComponents.Values.SelectMany(files => files)
            .SelectMany(file =>
            {
                var text = File.ReadAllText(Path.Combine(FeaturesFolder, file));
                var injected = RazorInjection().Matches(text).Select(match => match.Groups["type"].Value)
                    .Concat(CodeInjection().Matches(text).Select(match => match.Groups["type"].Value));
                return injected.Where(type => !AllowedInjections.Any(type.StartsWith)).Select(type => $"{file}: {type}");
            });

        Assert.That(offenders, Is.Empty, "A component the phone uses takes parameters, texts and IJSRuntime only.");
    }

    private static string FeaturesFolder => RepositoryLayout.ProjectFolder("Kazo.Jarvis.Features");

    private static IEnumerable<string> PhoneSources() =>
        RepositoryLayout.SourceFiles(RepositoryLayout.ProjectFolder(MobileUi), "*.razor")
            .Concat(RepositoryLayout.SourceFiles(RepositoryLayout.ProjectFolder(MobileUi), "*.cs"));

    [GeneratedRegex(@"Kazo\.Jarvis\.Features(\.[A-Z][A-Za-z]*)+")]
    private static partial Regex FeaturesNamespace();

    [GeneratedRegex(@"@inject\s+(?<type>[A-Za-z][\w.<>]*)")]
    private static partial Regex RazorInjection();

    [GeneratedRegex(@"\[Inject\]\s*(public|protected|internal|private)?\s*(?<type>[A-Za-z][\w.<>]*)")]
    private static partial Regex CodeInjection();
}
