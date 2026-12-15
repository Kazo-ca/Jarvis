using System.Text.Json.Serialization;
using Kazo.Jarvis.Kernel.Messages.Phone;
using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Features.Mobile.Calls;

/// <summary>
/// One call, as the call log keeps it in the collection <c>Mobile.Calls</c> of <c>jarvis.db</c> (ADR 0032, section 7).
/// Kept <see cref="PhoneCallLog.KeptFor"/>; « Tout effacer » erases it with the rest of the store.
/// </summary>
public sealed record CallRecord
{
    /// <summary>When the call started: the phones began to ring, or the user called.</summary>
    public DateTimeOffset At { get; init; }

    /// <summary>Who called.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<CallDirection>))]
    public CallDirection Direction { get; init; }

    /// <summary>How it ended.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<CallOutcome>))]
    public CallOutcome Outcome { get; init; }

    /// <summary>For a missed call, why.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<CallMissReason>))]
    public CallMissReason? MissReason { get; init; }

    /// <summary>The phone that answered, declined or called (<see cref="PhoneIdentity.Id"/>), or <see langword="null"/>.</summary>
    public string? PhoneId { get; init; }

    /// <summary>Its name when the call was made: the log outlives the pairing.</summary>
    public string? Phone { get; init; }

    /// <summary>The names of the phones that rang, for a call from Jarvis.</summary>
    public IReadOnlyList<string> Rang { get; init; } = [];

    /// <summary>When the user and Jarvis began to talk, or <see langword="null"/> when they did not.</summary>
    public DateTimeOffset? TalkFrom { get; init; }

    /// <summary>How long they talked; <see langword="null"/> when they did not, or the end was not seen.</summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>The call of the ring desk (<see cref="PhoneRing.Id"/>), for a call from Jarvis.</summary>
    public Guid? Ring { get; init; }

    /// <summary>Which call of the request it was (1 unless the settings allow retries).</summary>
    public int Attempt { get; init; }

    /// <summary>The request that made the phones ring, for a call from Jarvis.</summary>
    public Guid? Request { get; init; }

    /// <summary>Who asked: the title the phone showed.</summary>
    public string? RequestTitle { get; init; }

    /// <summary>The summary of the request the phone showed. Shown, never obeyed.</summary>
    public string? RequestText { get; init; }

    /// <summary>The actions asked during the call and their answer (work item stage5/5 fills it).</summary>
    public IReadOnlyList<CallAction> Actions { get; init; } = [];
}
