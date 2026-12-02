using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Diagnostics;

/// <summary>
/// The technical log of the phone: what the link, the pairing, the audio and the host write through <c>ILogger</c>,
/// kept in memory (the last <see cref="Kept"/> entries) and, when the host gives a folder, in a file that survives a
/// crash. A phone has no console and its files are out of reach: the journal screen shows these lines, the user can
/// share them, and the link sends them to the PC, whose log file then tells both sides of a test.
/// <para>
/// It belongs to the small kernel of the phone, with <c>Mobile/Link</c> and <c>Mobile/Native</c>: every slice writes
/// to it. A token never enters it: what looks like one is masked on the way in (<see cref="Mask"/>).
/// </para>
/// </summary>
public sealed partial class PhoneJournal
{
    /// <summary>The entries kept in memory.</summary>
    public const int Kept = 2000;

    /// <summary>The size at which the file becomes <see cref="PreviousFileName"/> and a new one starts.</summary>
    public const long FileBytes = 1024 * 1024;

    /// <summary>The file written now, in the folder given by the host.</summary>
    public const string FileName = "journal.log";

    /// <summary>The file before the last rotation.</summary>
    public const string PreviousFileName = "journal.previous.log";

    private readonly Lock gate = new();
    private readonly Queue<PhoneJournalEntry> entries = new();
    private readonly TimeProvider time;
    private readonly string? folder;
    private long sequence;

    /// <summary>Creates the journal.</summary>
    /// <param name="time">The clock of the lines.</param>
    /// <param name="folder">Where the file is kept, or <see langword="null"/> for memory only (the Web host).</param>
    public PhoneJournal(TimeProvider? time = null, string? folder = null)
    {
        this.time = time ?? TimeProvider.System;
        this.folder = folder;
    }

    /// <summary>Raised after each entry. May come from any thread.</summary>
    public event Action? Changed;

    /// <summary>The number of the last entry; 0 when there is none.</summary>
    public long Last
    {
        get
        {
            lock (gate)
            {
                return sequence;
            }
        }
    }

    /// <summary>Hides what looks like a token: the access token of a SignalR address and a bearer header.</summary>
    /// <param name="text">A line.</param>
    /// <returns>The line without the secret.</returns>
    public static string Mask(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Secret().Replace(text, "$1***");
    }

    /// <summary>Adds an entry.</summary>
    /// <param name="level">Its level.</param>
    /// <param name="category">Who writes, usually a type name.</param>
    /// <param name="message">The message.</param>
    /// <param name="exception">The error, if any.</param>
    public void Add(LogLevel level, string category, string message, Exception? exception = null)
    {
        ArgumentNullException.ThrowIfNull(category);
        var text = new StringBuilder()
            .Append(time.GetLocalNow().ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture))
            .Append(' ').Append(ShortName(level)).Append(' ')
            .Append(category[(category.LastIndexOf('.') + 1)..]).Append(": ").Append(message);
        if (exception is not null)
        {
            text.Append('\n').Append(Brief(exception));
        }

        PhoneJournalEntry entry;
        lock (gate)
        {
            entry = new PhoneJournalEntry(++sequence, level, Mask(text.ToString()));
            entries.Enqueue(entry);
            while (entries.Count > Kept)
            {
                entries.Dequeue();
            }

            Append(entry.Text);
        }

        Changed?.Invoke();
    }

    /// <summary>The entries in memory, oldest first.</summary>
    /// <returns>A copy.</returns>
    public IReadOnlyList<PhoneJournalEntry> Entries()
    {
        lock (gate)
        {
            return [.. entries];
        }
    }

    /// <summary>
    /// The next entries after <paramref name="after"/>, for the PC: at most <paramref name="mostLines"/> lines of at
    /// most <paramref name="longestLine"/> characters, <paramref name="mostCharacters"/> in all, and always one.
    /// </summary>
    /// <param name="after">The number of the last entry already sent.</param>
    /// <param name="mostLines">The most lines.</param>
    /// <param name="longestLine">The longest line; the rest is cut.</param>
    /// <param name="mostCharacters">The most characters, all lines together.</param>
    /// <returns>The lines, and the number of the last one (<paramref name="after"/> when there is none).</returns>
    public (IReadOnlyList<string> Lines, long Last) After(long after, int mostLines, int longestLine, int mostCharacters)
    {
        var lines = new List<string>();
        var last = after;
        var characters = 0;
        lock (gate)
        {
            foreach (var entry in entries)
            {
                if (entry.Number <= after)
                {
                    continue;
                }

                var line = entry.Text.Length > longestLine ? entry.Text[..longestLine] : entry.Text;
                if (lines.Count > 0 && (lines.Count >= mostLines || characters + line.Length > mostCharacters))
                {
                    break;
                }

                lines.Add(line);
                characters += line.Length;
                last = entry.Number;
            }
        }

        return (lines, last);
    }

    /// <summary>Everything kept, for sharing: the files when there are some (they go back further), otherwise the memory.</summary>
    /// <returns>The text.</returns>
    public string Export()
    {
        lock (gate)
        {
            if (folder is not null)
            {
                try
                {
                    var text = new StringBuilder();
                    foreach (var name in (string[])[PreviousFileName, FileName])
                    {
                        var file = Path.Combine(folder, name);
                        if (File.Exists(file))
                        {
                            text.Append(File.ReadAllText(file, Encoding.UTF8));
                        }
                    }

                    if (text.Length > 0)
                    {
                        return text.ToString();
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // The memory is shared instead.
                }
            }

            return string.Join('\n', entries.Select(entry => entry.Text)) + "\n";
        }
    }

    /// <summary>Empties the memory and the files.</summary>
    public void Clear()
    {
        lock (gate)
        {
            entries.Clear();
            if (folder is not null)
            {
                try
                {
                    File.Delete(Path.Combine(folder, FileName));
                    File.Delete(Path.Combine(folder, PreviousFileName));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Nothing to do: the lines stay.
                }
            }
        }

        Changed?.Invoke();
    }

    // Called under the gate. The log never takes the app down (a full storage).
    private void Append(string line)
    {
        if (folder is null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, FileName);
            if (File.Exists(file) && new FileInfo(file).Length > FileBytes)
            {
                File.Move(file, Path.Combine(folder, PreviousFileName), overwrite: true);
            }

            File.AppendAllText(file, time.GetLocalNow().ToString("yyyy-MM-dd ", CultureInfo.InvariantCulture) + line + "\n", Encoding.UTF8);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    // The type and message of each error of the chain, then where the first one was thrown: enough to name the cause
    // (a refused certificate, a closed port) without a page of stack per attempt.
    private static string Brief(Exception exception)
    {
        var text = new StringBuilder();
        var depth = 0;
        for (var current = exception; current is not null && depth < 6; current = current.InnerException, depth++)
        {
            text.Append(depth == 0 ? "  " : "\n  <- ").Append(current.GetType().FullName).Append(": ").Append(current.Message);
            if (current is System.Net.Sockets.SocketException socket)
            {
                text.Append(" [").Append(socket.SocketErrorCode).Append(']');
            }
        }

        var stack = exception.StackTrace?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(4);
        if (stack is not null)
        {
            foreach (var frame in stack)
            {
                text.Append("\n    ").Append(frame);
            }
        }

        return text.ToString();
    }

    private static string ShortName(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "---",
    };

    [GeneratedRegex(@"(access_token=|Bearer\s+)[^&\s'""]+", RegexOptions.IgnoreCase)]
    private static partial Regex Secret();
}

/// <summary>One line of the journal.</summary>
/// <param name="Number">Its number, growing by one.</param>
/// <param name="Level">Its level.</param>
/// <param name="Text">The time, the level, who wrote and the message; an error follows on more lines.</param>
public sealed record PhoneJournalEntry(long Number, LogLevel Level, string Text);
