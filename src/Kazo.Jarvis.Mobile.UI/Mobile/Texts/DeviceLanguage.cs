using System.Globalization;
using Kazo.Jarvis.Kernel.Localization;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Texts;

/// <summary>
/// The language of the phone's texts in a host without the PC's settings (the MAUI host): the language of the
/// device, English when it is neither English nor French (ADR 0008). Provisional: the phone may follow the assistant
/// language of the PC once the link carries it.
/// </summary>
public sealed class DeviceLanguage : IAssistantLanguageReader
{
    /// <inheritdoc />
    public AssistantLanguage Current => AssistantLanguage.ProposedFor(CultureInfo.CurrentUICulture);
}
