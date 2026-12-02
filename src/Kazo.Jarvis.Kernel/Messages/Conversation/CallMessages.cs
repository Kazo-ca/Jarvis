using Kazo.Jarvis.Kernel.Messaging;

namespace Kazo.Jarvis.Kernel.Messages.Conversation;

/// <summary>
/// Start the "Call" mode (ADR 0025, section 12) from a paired phone (ADR 0029, section 4): the conversation slice
/// starts it, and Jarvis listens to that phone at once and after each answer.
/// </summary>
/// <param name="Device">The paired phone that calls.</param>
public sealed record CallStartRequested(string Device) : IEvent;

/// <summary>Hang up (ADR 0029, section 4): the call ends, as with "goodbye".</summary>
public sealed record CallEndRequested : IEvent;

/// <summary>The call started or ended (US5.7). Published by the conversation slice after every change.</summary>
/// <param name="Active">Whether a call goes on.</param>
/// <param name="Device">The paired phone the call listens to, or <see langword="null"/> for the PC.</param>
public sealed record CallStateChanged(bool Active, string? Device) : IEvent;
