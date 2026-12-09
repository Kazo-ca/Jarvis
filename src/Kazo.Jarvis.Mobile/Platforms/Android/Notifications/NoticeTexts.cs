using System.Globalization;

namespace Kazo.Jarvis.Mobile.Notifications;

/// <summary>
/// The texts of the Android notifications (ADR 0030), in the language of the device: French or English. Android shows
/// them outside the Blazor screen, so they cannot come from its resources.
/// </summary>
internal static class NoticeTexts
{
    private static bool French => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr";

    public static string LinkChannel => French ? "Lien avec le PC" : "Link with the PC";

    public static string RequestsChannel => French ? "Demandes d'interaction" : "Interaction requests";

    public static string AnnouncementsChannel => French ? "Annonces" : "Announcements";

    public static string CallsChannel => French ? "Appels de Jarvis" : "Calls from Jarvis";

    public static string Calling => French ? "Jarvis vous appelle" : "Jarvis is calling";

    public static string Accept => French ? "Accepter" : "Accept";

    public static string Decline => French ? "Refuser" : "Decline";

    public static string UnlockTitle => French ? "Approuver l'action de Jarvis" : "Approve the action of Jarvis";

    public static string Approve => French ? "Approuver" : "Approve";

    public static string Refuse => French ? "Refuser" : "Refuse";

    public static string OpenConversation => French ? "Ouvrir la conversation" : "Open the conversation";

    public static string OpenToApprove => French ? "Ouvrez l'appli pour approuver." : "Open the app to approve.";

    public static string Quit => French ? "Quitter" : "Quit";

    public static string Title => "Jarvis";

    public static string Connected(string pc) => French ? $"Connecté à {pc}" : $"Connected to {pc}";

    public static string Unreachable => French ? "PC injoignable, nouvel essai…" : "PC unreachable, trying again…";

    public static string Connecting => French ? "Connexion au PC…" : "Reaching the PC…";

    public static string NotPaired => French ? "Non jumelé" : "Not paired";
}
