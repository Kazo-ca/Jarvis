using System.Globalization;
using System.Text.RegularExpressions;

namespace Kazo.Jarvis.Features.Conversation.Dialogue;

/// <summary>
/// « Pour la tâche 3, … » said in the thread of a subject (ADR 0026, section 4): by voice it is worth the
/// <c>T3&gt;</c> written there. The number may be heard as a word, from one to ten.
/// </summary>
/// <param name="Number">The number of the task, from 1.</param>
/// <param name="Text">What is said to it, without the prefix.</param>
internal sealed partial record SpokenTask(int Number, string Text)
{
    private static readonly Dictionary<string, int> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["un"] = 1, ["une"] = 1, ["deux"] = 2, ["trois"] = 3, ["quatre"] = 4, ["cinq"] = 5,
        ["six"] = 6, ["sept"] = 7, ["huit"] = 8, ["neuf"] = 9, ["dix"] = 10,
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5,
        ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
    };

    /// <summary>Reads what was heard.</summary>
    /// <param name="heard">The transcription.</param>
    /// <returns>The task and the rest, or <see langword="null"/> when it does not begin by naming a task.</returns>
    public static SpokenTask? Parse(string? heard)
    {
        var match = Prefix().Match(heard ?? string.Empty);
        if (!match.Success)
        {
            return null;
        }

        var said = match.Groups["number"].Value;
        var number = int.TryParse(said, NumberStyles.None, CultureInfo.InvariantCulture, out var digits) ? digits : Words.GetValueOrDefault(said);
        var text = match.Groups["text"].Value.Trim();
        return number > 0 && text.Length > 0 ? new SpokenTask(number, text) : null;
    }

    // « pour la tâche 3, … », « à la tâche trois : … », « for task 3, … », « to task three … ». Whisper writes the
    // accent or not, a comma, a colon, a period or nothing after the number.
    [GeneratedRegex(
        @"^\s*(?:(?:pour|à|a)\s+la\s+t[âa]che|(?:for|to)\s+(?:the\s+)?task)\s+(?:num[ée]ro\s+|number\s+)?(?<number>\d{1,4}|\p{L}+)\s*[,.:;]?\s+(?<text>\S.*)$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Prefix();
}
