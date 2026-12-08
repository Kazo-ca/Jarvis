using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;

namespace Kazo.Jarvis.Tests.E2E.Scenarios;

/// <summary>
/// The projects view on the Web host (work item stage2/24-projects-view; ADR 0026; ADR 0027): a double click on the
/// orb opens it; a session that belongs to no project shows in « Général » with its task, its sub-tasks and its
/// thread; a task that waits is listed in « À traiter »; once its folder has a project, the session moves there.
/// </summary>
[TestFixture]
public sealed class ProjectsViewTests : PageTest
{
    private const string Folder = "/home/demo/projets/kazo-bar";
    private const string HandTitle = "corrige le pied de page";
    private const string General = "_general";

    private ILocator Root => Page.Locator("#jarvis-root");

    // The orb that is on the screen: the one of the page, or the one the view shows while it holds the orb
    // (ADR 0031, section 3). Never both.
    private ILocator Orb => Page.Locator(".orb-frame:not([hidden]) .orb, [data-dialog-key='Projects.View']:not([hidden]) [data-view-orb] .orb");

    private ILocator PageOrb => Page.Locator(".orb-frame");

    private ILocator View => Page.Locator("[data-dialog-key='Projects.View'] [data-projects-view]");

    private ILocator Settings => Page.Locator("[data-dialog-key='Settings.Window']");

    private ILocator HandStep => View.Locator("[data-step]").Filter(new() { HasTextString = HandTitle });

    [SetUp]
    public async Task OpenHome()
    {
        await Page.GotoAsync(WebHost.BaseAddress.ToString());
        await Expect(Root).ToHaveAttributeAsync("data-interactive", "true");
        await RestoreAsync();
    }

    [TearDown]
    public Task Restore() => RestoreAsync();

    [Test]
    public async Task The_view_draws_its_own_bar_with_the_status_of_Jarvis_and_the_buttons_of_its_window()
    {
        // ADR 0031, sections 1 and 2: no frame of the host around the view; its bar shows the state of the
        // assistant, the model, the projects, the sessions, the spend and the time, and carries the buttons.
        await Orb.DblClickAsync();
        var window = Page.Locator("[data-dialog-key='Projects.View']");
        var bar = window.Locator("[data-status-bar]");
        await Expect(window.Locator(".dialog-close")).ToHaveCountAsync(0);
        await Expect(bar.Locator("[data-status-look]")).ToHaveAttributeAsync("data-status-look", "Idle");
        await Expect(bar.Locator("[data-status-model]")).Not.ToBeEmptyAsync();
        await Expect(bar.Locator("[data-status-projects]")).ToBeVisibleAsync();
        await Expect(bar.Locator("[data-status-spend]")).ToBeVisibleAsync();
        await Expect(bar.Locator("[data-status-clock]")).Not.ToBeEmptyAsync();

        // The state follows the assistant.
        await Orb.ClickAsync();
        await Expect(bar.Locator("[data-status-look]")).ToHaveAttributeAsync("data-status-look", "Listening");
        await Orb.ClickAsync();
        await Expect(bar.Locator("[data-status-look]")).ToHaveAttributeAsync("data-status-look", "Idle");

        // Maximize / restore, then minimize: the window stays open, and asking for the view brings it back.
        var maximize = bar.Locator("[data-window-maximize]");
        await Expect(maximize).ToHaveAttributeAsync("data-window-maximized", "true");
        await maximize.ClickAsync();
        await Expect(maximize).ToHaveAttributeAsync("data-window-maximized", "false");
        await bar.DblClickAsync(new() { Position = new() { X = 40, Y = 10 } });
        await Expect(maximize).ToHaveAttributeAsync("data-window-maximized", "true");
        await bar.Locator("[data-window-minimize]").ClickAsync();
        await Expect(window).ToHaveAttributeAsync("data-dialog-minimized", "true");
        await Expect(window).ToBeHiddenAsync();
        await Orb.DblClickAsync();
        await Expect(window).ToHaveAttributeAsync("data-dialog-minimized", "false");
        await Expect(View).ToBeVisibleAsync();

        // The gear opens the settings; the cross closes the view.
        await bar.Locator("[data-status-settings]").ClickAsync();
        await Expect(Settings).ToHaveCountAsync(1);
        await Settings.Locator(".dialog-close").ClickAsync();
        await bar.Locator("[data-window-close]").ClickAsync();
        await Expect(window).ToHaveCountAsync(0);
    }

    [Test]
    public async Task The_orb_has_its_place_in_the_view_and_the_floating_orb_is_hidden_meanwhile()
    {
        // ADR 0031, section 3.
        await Expect(PageOrb).ToBeVisibleAsync();
        await Orb.DblClickAsync();
        var window = Page.Locator("[data-dialog-key='Projects.View']");
        var inView = window.Locator("[data-view-orb] .orb");
        await Expect(inView).ToBeVisibleAsync();
        await Expect(PageOrb).ToBeHiddenAsync();

        // It is on every entry of the rail, and it is the same orb: a click listens, a second one cancels.
        await View.Locator($"[data-rail='{General}']").ClickAsync();
        await Expect(inView).ToHaveCountAsync(1);
        await View.Locator("[data-rail='_attention']").ClickAsync();
        await Expect(inView).ToHaveCountAsync(1);
        await inView.ClickAsync();
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Listening");
        await inView.ClickAsync();
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Idle");

        // Minimized, the view gives the orb back; asked for again, it takes it back.
        await window.Locator("[data-window-minimize]").ClickAsync();
        await Expect(PageOrb).ToBeVisibleAsync();
        await Orb.DblClickAsync();
        await Expect(inView).ToBeVisibleAsync();
        await Expect(PageOrb).ToBeHiddenAsync();

        // The gesture that opens the view closes it, and the floating orb comes back.
        await inView.DblClickAsync();
        await Expect(window).ToHaveCountAsync(0);
        await Expect(PageOrb).ToBeVisibleAsync();
    }

    [Test]
    public async Task A_double_click_on_the_orb_opens_the_view_and_a_single_click_still_listens()
    {
        await Orb.DblClickAsync();
        await Expect(View).ToHaveAttributeAsync("data-projects-rail", "_all");
        await Expect(View.Locator($"[data-project-card='{General}']")).ToHaveCountAsync(1);
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Idle");

        // The built-in project is always in the rail, and "+" leads to the page where a project is made.
        await View.Locator("[data-rail-new]").ClickAsync();
        await Expect(Settings.Locator("[data-settings-page='Projects.Catalog']")).ToHaveAttributeAsync("aria-current", "page");
        await CloseDialogsAsync();

        await Orb.ClickAsync();
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Listening");
        await Orb.ClickAsync();
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Idle");
    }

    [Test]
    public async Task A_session_of_no_project_shows_in_the_built_in_project_with_its_task_its_sub_tasks_and_its_thread()
    {
        await PressAsync("#hand-session-work");
        await Orb.DblClickAsync();

        // « Tous les projets »: the folder asks for its project, the card of « Général » names what runs.
        await Expect(View.Locator($"[data-folder-card='{Folder}']")).ToHaveCountAsync(1);
        // Sessions of other scenarios may still run in the host: only the one of this scenario is looked for.
        await Expect(View.Locator($"[data-project-card='{General}'] [data-card-running]").Filter(new() { HasTextString = HandTitle })).ToHaveCountAsync(1);

        await View.Locator($"[data-rail='{General}']").ClickAsync();
        await Expect(View.Locator($"[data-project-panel='{General}']")).ToHaveCountAsync(1);
        await View.Locator("[data-subject='kazo-bar']").ClickAsync();
        await Expect(View.Locator("[data-subject-title]")).ToHaveTextAsync("kazo-bar");
        await Expect(HandStep).ToHaveAttributeAsync("data-step-kind", "Active");
        await Expect(HandStep).ToHaveAttributeAsync("data-step-amber", "false");
        await Expect(View.Locator("[data-thread-line='Opened']").First).ToContainTextAsync(HandTitle);
        await Expect(View.Locator("[data-projects-find]")).ToHaveCountAsync(1);

        // Its sub-task is shown on the line of the task in progress, never as a task of the subject.
        await PressAsync("#hand-session-subtask");
        var label = await HandStep.GetAttributeAsync("data-step");
        await Expect(View.Locator($"[data-step-subtasks='{label}']")).ToContainTextAsync("cherche les pieds de page");
        await Expect(View.Locator("[data-step]").Filter(new() { HasTextString = "cherche les pieds de page" })).ToHaveCountAsync(0);

        // The thread of the task opens on the right, in place of the search, and closes.
        await HandStep.ClickAsync();
        var thread = View.Locator("[data-task-thread]");
        await Expect(thread.Locator("[data-task-status]")).ToContainTextAsync("Claude Code");
        await Expect(thread.Locator("[data-task-subtasks]")).ToContainTextAsync("cherche les pieds de page");
        // A session started by hand has no log: its hooks tell Jarvis its state, not its tools.
        await Expect(thread.Locator("[data-task-log-none]")).ToHaveCountAsync(1);
        await Expect(thread.Locator("[data-task-files]")).ToHaveCountAsync(0);
        await Expect(View.Locator("[data-projects-find]")).ToHaveCountAsync(0);
        await thread.Locator("[data-task-close]").ClickAsync();
        await Expect(thread).ToHaveCountAsync(0);

        // The search finds the task by a word of its title.
        await View.Locator("#pv-find").FillAsync("pied de page");
        await Expect(View.Locator("[data-find-hit]").First).ToContainTextAsync(HandTitle);
        await View.Locator("#pv-find").FillAsync("zzz");
        await Expect(View.Locator("[data-find-hit]")).ToHaveCountAsync(0);
        await Expect(View.Locator("[data-find-none]")).ToHaveCountAsync(1);

        // Work item 39: the results are said day by day, a filter keeps a kind of task, and Ctrl+K leads back
        // to the search from the thread of a task.
        await View.Locator("#pv-find").FillAsync(string.Empty);
        await Expect(View.Locator("[data-find-day]")).Not.ToHaveCountAsync(0);
        await View.Locator("[data-find-filter='Done']").ClickAsync();
        await Expect(View.Locator("[data-find-filter='Done']")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(View.Locator("[data-find-hit]").Filter(new() { HasTextString = HandTitle })).ToHaveCountAsync(0);
        await View.Locator("[data-find-filter='Active']").ClickAsync();
        await Expect(View.Locator("[data-find-hit]").First).ToContainTextAsync(HandTitle);
        await View.Locator("[data-find-filter='All']").ClickAsync();
        await HandStep.ClickAsync();
        await Expect(thread.Locator("[data-task-back]")).ToHaveCountAsync(1);
        await thread.Locator("[data-task-status]").ClickAsync();
        await Page.Keyboard.PressAsync("Control+k");
        await Expect(thread).ToHaveCountAsync(0);
        await Expect(View.Locator("#pv-find")).ToBeFocusedAsync();
    }

    [Test]
    public async Task A_task_that_waits_is_amber_listed_in_what_to_handle_and_one_click_opens_its_thread()
    {
        await PressAsync("#hand-session-work");
        await Orb.DblClickAsync();
        var attention = View.Locator("[data-rail='_attention']");
        await Expect(attention.Locator("[data-rail-badge]")).ToHaveCountAsync(0);

        await PressAsync("#hand-session-wait");
        await Expect(attention.Locator("[data-rail-badge]")).ToHaveTextAsync("1");
        await Expect(View.Locator($"[data-rail='{General}'] [data-rail-badge]")).ToHaveTextAsync("1");

        await attention.ClickAsync();
        var item = View.Locator("[data-attention]").Filter(new() { HasTextString = HandTitle });
        await Expect(item).ToHaveCountAsync(1);
        await item.ClickAsync();
        await Expect(View).ToHaveAttributeAsync("data-projects-rail", General);
        await Expect(View.Locator("[data-task-thread]")).ToContainTextAsync(HandTitle);
        await Expect(HandStep).ToHaveAttributeAsync("data-step-amber", "true");
        await Expect(View.Locator("[data-thread-line='Waiting']")).ToHaveCountAsync(1);

        // It no longer waits: nothing is left to handle.
        await PressAsync("#hand-session-work");
        await Expect(attention.Locator("[data-rail-badge]")).ToHaveCountAsync(0);
        await attention.ClickAsync();
        await Expect(View.Locator("[data-projects-nothing]")).ToHaveCountAsync(1);
    }

    [Test]
    public async Task The_request_of_a_session_is_allowed_from_its_card_in_what_to_handle()
    {
        // A session started by Jarvis asks to write a file: the request waits on its card (mock-up 2).
        const string documents = "/home/demo/Documents";
        await AllowFolderAsync(documents, true);
        try
        {
            await Page.ClickAsync("#open-conversation");
            var text = Page.Locator("[data-conversation-text]");
            await text.FillAsync("Ask Claude Code to write the notes");
            await text.PressAsync("Enter");
            var confirmation = Page.Locator("[data-dialog-key='Permissions.Confirmation']");
            await Expect(confirmation).ToHaveCountAsync(1, new() { Timeout = 10_000 });
            await Expect(Root).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 20_000 });

            await Orb.DblClickAsync();
            var attention = View.Locator("[data-rail='_attention']");
            await Expect(attention.Locator("[data-rail-badge]")).ToHaveTextAsync("1");
            await attention.ClickAsync();
            var card = View.Locator("[data-attention-decides='true']");
            await Expect(card).ToHaveCountAsync(1);
            await Expect(card.Locator("[data-attention-summary]")).ToHaveTextAsync($"Claude Code wants to write the file {documents}/NOTES.md in Documents.");

            // A click here is the click of the confirmation window: the request closes, the session goes on.
            await card.Locator("[data-attention-allow]").ClickAsync();
            await Expect(confirmation).ToHaveCountAsync(0);
            await Expect(View.Locator("[data-attention-allow]")).ToHaveCountAsync(0);
            await Expect(Page.Locator("#claude-code")).ToHaveAttributeAsync("data-last-task-status", "Done", new() { Timeout = 10_000 });
            await Expect(attention.Locator("[data-rail-badge]")).ToHaveCountAsync(0);
        }
        finally
        {
            await AllowFolderAsync(documents, false);
        }
    }

    private async Task AllowFolderAsync(string folder, bool allowed)
    {
        await CloseDialogsAsync();
        await Page.ClickAsync("#open-settings");
        await Settings.Locator("[data-settings-page='Tools.Files']").ClickAsync();
        if (allowed)
        {
            await Settings.Locator("[data-allowed-folder-input]").FillAsync(folder);
            await Settings.Locator("[data-allowed-folder-add]").ClickAsync();
            await Expect(Settings.Locator($"[data-allowed-folder='{folder}']")).ToHaveAttributeAsync("data-folder-usable", "true");
        }
        else
        {
            var folders = Settings.Locator("[data-allowed-folder-remove]");
            for (var left = await folders.CountAsync(); left > 0; left--)
            {
                await folders.First.ClickAsync();
                await Expect(folders).ToHaveCountAsync(left - 1);
            }
        }

        await CloseDialogsAsync();
    }

    [Test]
    public async Task A_subject_on_a_branch_of_a_GitHub_repository_shows_its_branch_and_its_pull_request()
    {
        // ADR 0033: the simulated GitHub knows a pull request for this branch.
        await PressAsync("#hand-session-branch");
        await Orb.DblClickAsync();
        await View.Locator($"[data-rail='{General}']").ClickAsync();
        var subject = View.Locator("[data-subject='github.com/kazo-ca/bar']");
        await Expect(subject.Locator("[data-subject-tag-pull]")).ToHaveTextAsync("PR 7");
        await subject.ClickAsync();
        await Expect(View.Locator("[data-subject-branch]")).ToHaveAttributeAsync("data-subject-branch", "feature/tray-menu");
        var pull = View.Locator("[data-subject-pull]");
        await Expect(pull).ToHaveAttributeAsync("data-subject-pull", "7");
        await Expect(pull).ToContainTextAsync("PR 7 · open");
        await Expect(pull).ToHaveAttributeAsync("title", "Menu de la zone de notification");
    }

    [Test]
    public async Task Once_its_folder_has_a_project_the_session_is_shown_in_that_project()
    {
        await PressAsync("#hand-session-work");
        await Orb.DblClickAsync();
        await View.Locator($"[data-folder-card='{Folder}']").ClickAsync();
        var request = Settings.Locator($"[data-project-request='{Folder}']");
        await request.Locator("[data-project-request-name]").FillAsync("Kazo Bar");
        await request.Locator("[data-project-request-create]").ClickAsync();
        await Expect(request).ToHaveCountAsync(0);
        await Settings.Locator(".dialog-close").ClickAsync();

        // The view followed the catalog without being opened again.
        await Expect(View.Locator($"[data-folder-card='{Folder}']")).ToHaveCountAsync(0);
        var rail = View.Locator("[data-rail='kazo-bar']");
        await Expect(rail).ToHaveTextAsync("KB");
        await rail.ClickAsync();
        await Expect(View.Locator("[data-project-panel='kazo-bar'] [data-project-folder]")).ToHaveTextAsync(Folder);
        await Expect(HandStep).ToHaveCountAsync(1);

        // Closed and opened again, the view is where the user left it.
        await CloseDialogsAsync();
        await Orb.DblClickAsync();
        await Expect(View).ToHaveAttributeAsync("data-projects-rail", "kazo-bar");
    }

    [Test]
    public async Task A_message_written_in_the_thread_of_a_subject_is_answered_there_and_T1_names_a_task_of_a_session_started_by_hand()
    {
        await PressAsync("#hand-session-work");
        await Orb.DblClickAsync();
        await View.Locator($"[data-rail='{General}']").ClickAsync();
        await View.Locator("[data-subject='kazo-bar']").ClickAsync();
        var text = View.Locator("[data-thread-text]");
        var send = View.Locator("[data-thread-send]");
        var requests = View.Locator("[data-thread-message='request']");
        var answers = View.Locator("[data-thread-message='answer']");
        await Expect(send).ToBeDisabledAsync();
        var before = await requests.CountAsync();

        // Written to the subject: the request and its answer take their place in the thread.
        await text.FillAsync("où en est le pied de page ?");
        await Expect(send).ToBeEnabledAsync();
        await send.ClickAsync();
        await Expect(requests).ToHaveCountAsync(before + 1);
        await Expect(requests.Last).ToContainTextAsync("où en est le pied de page ?");
        await Expect(answers.Last).ToHaveAttributeAsync("data-thread-pending", "false", new() { Timeout = 20_000 });
        await Expect(answers.Last).Not.ToBeEmptyAsync();
        await Expect(text).ToHaveValueAsync(string.Empty);
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 20_000 });

        // A task the subject does not have is refused, and what was written is kept.
        await text.FillAsync("T99> non");
        await send.ClickAsync();
        await Expect(View.Locator("[data-thread-problem]")).ToContainTextAsync("T99");
        await Expect(text).ToHaveValueAsync("T99> non");
        await Expect(requests).ToHaveCountAsync(before + 1);

        // « T1> … » answers the task: the message carries its tag, without the prefix, and shows in the thread of the task.
        var label = await HandStep.GetAttributeAsync("data-step");
        await text.FillAsync($"{label}> oui, on fait comme ça");
        await send.ClickAsync();
        await Expect(View.Locator("[data-thread-problem]")).ToHaveCountAsync(0);
        await Expect(requests).ToHaveCountAsync(before + 2);
        await Expect(requests.Last.Locator("[data-thread-tag]")).ToHaveTextAsync(label!);
        await Expect(requests.Last).ToContainTextAsync("oui, on fait comme ça");
        await Expect(requests.Last).Not.ToContainTextAsync(">");
        await Expect(answers.Last).ToHaveAttributeAsync("data-thread-pending", "false", new() { Timeout = 20_000 });

        // Its session was started by hand: Jarvis does not write to it, says so, and keeps the message.
        await Expect(answers.Last).ToContainTextAsync("started by hand");
        await requests.Last.Locator("[data-thread-tag]").ClickAsync();
        await Expect(View.Locator("[data-task-thread] [data-task-messages]")).ToContainTextAsync("oui, on fait comme ça");
    }

    [Test]
    public async Task A_subject_of_the_built_in_project_that_took_four_tasks_is_offered_as_a_project_and_its_thread_follows()
    {
        // Four sessions ended in the same folder, a fifth works there: the subject takes a lot of room.
        for (var session = 0; session < 4; session++)
        {
            await PressAsync("#hand-session-work");
            await PressAsync("#hand-session-end");
        }

        await PressAsync("#hand-session-work");
        await Orb.DblClickAsync();
        await View.Locator($"[data-rail='{General}']").ClickAsync();

        // The panel says it in a few words; its button leads to the card in the thread of the subject (mock-up 4).
        var brief = View.Locator("[data-offer-panel='kazo-bar']");
        await Expect(brief).ToContainTextAsync("kazo-bar");
        await brief.Locator("[data-offer-open]").ClickAsync();
        await Expect(View.Locator("[data-subject-thread='kazo-bar']")).ToHaveCountAsync(1);
        var offer = View.Locator("[data-thread] [data-offer='kazo-bar']");
        await Expect(View.Locator("[data-thread-line='Offer']")).ToHaveCountAsync(1);
        await Expect(offer.Locator("[data-offer-folder]")).ToContainTextAsync(Folder);
        await Expect(offer.Locator("[data-offer-name]")).ToHaveValueAsync("kazo-bar");

        // A message written in the thread of the subject before the project exists.
        await WriteAsync("note pour le futur projet");
        var requests = View.Locator("[data-thread-message='request']");
        await Expect(requests.Last).ToContainTextAsync("note pour le futur projet");
        await Expect(View.Locator("[data-thread-message='answer']").Last).ToHaveAttributeAsync("data-thread-pending", "false", new() { Timeout = 20_000 });
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 20_000 });

        // The user names the project and creates it: the view moves to it, with the tasks and what was written.
        await offer.Locator("[data-offer-name]").FillAsync("Kazo Bar");
        await offer.Locator("[data-offer-create]").ClickAsync();
        await Expect(View).ToHaveAttributeAsync("data-projects-rail", "kazo-bar");
        await Expect(View.Locator("[data-project-panel='kazo-bar'] [data-project-folder]")).ToHaveTextAsync(Folder);
        await Expect(offer).ToHaveCountAsync(0);
        await View.Locator("[data-project-panel='kazo-bar'] [data-subject]").First.ClickAsync();
        await Expect(HandStep).ToHaveCountAsync(1);
        await Expect(requests.Filter(new() { HasTextString = "note pour le futur projet" })).ToHaveCountAsync(1);

        // Without the project the offer is back; put off, it leaves the panel.
        await RestoreAsync();
        await Orb.DblClickAsync();
        await View.Locator($"[data-rail='{General}']").ClickAsync();
        await Expect(brief).ToHaveCountAsync(1);
        await View.Locator("[data-subject='kazo-bar']").ClickAsync();
        await Expect(offer).ToHaveCountAsync(1);
        await offer.Locator("[data-offer-later]").ClickAsync();
        await Expect(offer).ToHaveCountAsync(0);
        await Expect(brief).ToHaveCountAsync(0);
        await Expect(View.Locator("[data-thread-line='Offer']")).ToHaveCountAsync(0);
        await Expect(View.Locator("[data-subject='kazo-bar']")).ToHaveCountAsync(1);
    }

    [Test]
    public async Task A_subject_the_user_makes_has_a_thread_at_once_and_a_work_asked_there_is_its_task()
    {
        // A project whose folder Claude Code may work in.
        await PressAsync("#hand-session-work");
        await Orb.DblClickAsync();
        await View.Locator($"[data-folder-card='{Folder}']").ClickAsync();
        var request = Settings.Locator($"[data-project-request='{Folder}']");
        await request.Locator("[data-project-request-name]").FillAsync("Kazo Bar");
        await request.Locator("[data-project-request-create]").ClickAsync();
        var entry = Settings.Locator("[data-project='kazo-bar']");
        await entry.Locator("[data-project-allow]").ClickAsync();
        await entry.Locator("[data-project-allow-confirm]").ClickAsync();
        await Expect(entry).ToHaveAttributeAsync("data-project-allowed", "true");
        await Settings.Locator(".dialog-close").ClickAsync();
        await View.Locator("[data-rail='kazo-bar']").ClickAsync();

        // « + Nouveau sujet »: a name is enough, the subject opens with no task and a thread to write in.
        var name = "Refonte du menu " + Guid.NewGuid().ToString("N")[..6];
        await View.Locator("[data-subject-new]").ClickAsync();
        await Expect(View.Locator("[data-subject-new-create]")).ToBeDisabledAsync();
        await View.Locator("[data-subject-new-name]").FillAsync(name);
        await View.Locator("[data-subject-new-create]").ClickAsync();
        await Expect(View.Locator("[data-subject-title]")).ToHaveTextAsync(name);
        await Expect(View.Locator("[data-steps-none]")).ToHaveCountAsync(1);
        await Expect(View.Locator("[data-step]")).ToHaveCountAsync(0);
        await Expect(View.Locator("[data-subject][aria-current='true']")).ToContainTextAsync(name);

        await WriteAsync("que reste-t-il pour le menu ?");
        await Expect(View.Locator("[data-thread-message='request']")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex("que reste-t-il pour le menu"));
        await Expect(View.Locator("[data-thread-message='answer']").Last).ToHaveAttributeAsync("data-thread-pending", "false", new() { Timeout = 20_000 });

        // A work handed to Claude Code from this thread starts in the folder of the project and is a task of the subject.
        await WriteAsync("Ask Claude Code to write the notes");
        var step = View.Locator("[data-step]").Filter(new() { HasTextString = "write the notes" });
        await Expect(step).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await Expect(step).ToHaveAttributeAsync("data-step", "T1");
        await Expect(View.Locator("[data-steps-none]")).ToHaveCountAsync(0);
        var confirmation = Page.Locator("[data-dialog-key='Permissions.Confirmation']");
        await Expect(confirmation.Locator("[data-confirmation-summary]")).ToContainTextAsync($"{Folder}/NOTES.md", new() { Timeout = 15_000 });
        await confirmation.Locator("[data-confirmation-approve]").ClickAsync();
        await Expect(step).ToHaveAttributeAsync("data-step-kind", "Done", new() { Timeout = 15_000 });
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 30_000 });

        // The thread of the task lists the file the session wrote, from the folder of the task, and shows its
        // full log on request: the tool, the file once written, what the session said and its end.
        await step.ClickAsync();
        var thread = View.Locator("[data-task-thread]");
        await Expect(thread.Locator("[data-task-files] li")).ToHaveTextAsync(new[] { "NOTES.md" });
        await Expect(thread.Locator("[data-task-log]")).ToHaveCountAsync(0);
        await thread.Locator("[data-task-log-toggle]").ClickAsync();
        var log = thread.Locator("[data-task-log]");
        await Expect(log.Locator("[data-log-kind='Tool']")).ToContainTextAsync($"Write {Folder}/NOTES.md");
        await Expect(log.Locator("[data-log-kind='File']")).ToHaveCountAsync(1);
        await Expect(log.Locator("[data-log-kind='Said']")).ToContainTextAsync("NOTES.md");
        await Expect(log.Locator("[data-log-kind='Ended']")).ToHaveCountAsync(1);
        await Expect(log.Locator("li")).Not.ToContainTextAsync(new[] { "Écrit par la session simulée." });
        await thread.Locator("[data-task-log-toggle]").ClickAsync();
        await Expect(log).ToHaveCountAsync(0);

        // The folder allowed for this scenario is taken back: the host keeps its settings.
        await Page.ClickAsync("#open-settings");
        await Settings.Locator("[data-settings-page='Tools.Files']").ClickAsync();
        await Settings.Locator($"[data-allowed-folder='{Folder}'] [data-allowed-folder-remove]").ClickAsync();
        await Expect(Settings.Locator($"[data-allowed-folder='{Folder}']")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task A_message_written_while_Jarvis_listens_waits_in_the_thread_and_is_sent_when_Jarvis_is_at_rest()
    {
        await PressAsync("#hand-session-work");
        await Orb.DblClickAsync();
        await View.Locator($"[data-rail='{General}']").ClickAsync();
        await View.Locator("[data-subject='kazo-bar']").ClickAsync();
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 30_000 });
        var text = View.Locator("[data-thread-text]");
        var waiting = View.Locator("[data-thread-kept]");
        var requests = View.Locator("[data-thread-message='request']");
        var before = await requests.CountAsync();

        // Jarvis listens: the message is taken, shown as waiting, and can be taken back.
        await PressAsync("#simulate-hotkey");
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Listening");
        await text.FillAsync("un message à retirer");
        await View.Locator("[data-thread-send]").ClickAsync();
        await Expect(text).ToHaveValueAsync(string.Empty);
        await Expect(waiting).ToHaveCountAsync(1);
        await Expect(View.Locator("[data-thread-problem]")).ToHaveCountAsync(0);
        await waiting.Locator("[data-thread-kept-remove]").ClickAsync();
        await Expect(waiting).ToHaveCountAsync(0);

        // Another one waits; once Jarvis is at rest it is sent and answered, and nothing waits any more.
        await text.FillAsync("gardé pendant que Jarvis écoute");
        await View.Locator("[data-thread-send]").ClickAsync();
        await Expect(waiting).ToContainTextAsync("gardé pendant que Jarvis écoute");
        await Expect(requests).ToHaveCountAsync(before);
        await PressAsync("#simulate-hotkey");
        await Expect(waiting).ToHaveCountAsync(0, new() { Timeout = 20_000 });
        await Expect(requests).ToHaveCountAsync(before + 1);
        await Expect(requests.Last).ToContainTextAsync("gardé pendant que Jarvis écoute");
        await Expect(View.Locator("[data-thread-message='answer']").Last).ToHaveAttributeAsync("data-thread-pending", "false", new() { Timeout = 20_000 });
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 30_000 });
    }

    [Test]
    public async Task The_thresholds_of_the_offer_are_set_on_their_page_and_a_value_out_of_range_changes_nothing()
    {
        await Page.ClickAsync("#open-settings");
        await Settings.Locator("[data-settings-page='Projects.View']").ClickAsync();
        var tasks = Settings.Locator("[data-offer-tasks]");
        await Expect(tasks).ToHaveValueAsync("4");
        await Expect(Settings.Locator("[data-offer-messages]")).ToHaveValueAsync("30");
        await Expect(Settings.Locator("[data-offer-days]")).ToHaveValueAsync("7");
        await Expect(Settings.Locator("[data-offer-later-days]")).ToHaveValueAsync("7");

        await tasks.FillAsync("6");
        await tasks.BlurAsync();
        await Expect(Settings.Locator("[data-offer-settings-problem]")).ToHaveCountAsync(0);

        // Kept: the page shows it again when it is opened again.
        await Settings.Locator("[data-settings-page='Settings.Language']").ClickAsync();
        await Settings.Locator("[data-settings-page='Projects.View']").ClickAsync();
        await Expect(tasks).ToHaveValueAsync("6");

        await tasks.FillAsync("0");
        await tasks.BlurAsync();
        await Expect(Settings.Locator("[data-offer-settings-problem]")).ToHaveCountAsync(1);
        await Settings.Locator("[data-settings-page='Settings.Language']").ClickAsync();
        await Settings.Locator("[data-settings-page='Projects.View']").ClickAsync();
        await Expect(tasks).ToHaveValueAsync("6");

        // The host keeps its settings: the other scenarios count on four tasks.
        await tasks.FillAsync("4");
        await tasks.BlurAsync();
        await Expect(Settings.Locator("[data-offer-settings-problem]")).ToHaveCountAsync(0);
    }

    // Work item stage2/32-speak-in-thread: the microphone of a thread and the agent chosen there (ADR 0026, section 4).
    [Test]
    public async Task What_is_said_from_a_thread_is_written_there_for_the_task_named_and_the_agent_chosen_answers()
    {
        await PressAsync("#hand-session-work");
        await Orb.DblClickAsync();
        await View.Locator($"[data-rail='{General}']").ClickAsync();
        await View.Locator("[data-subject='kazo-bar']").ClickAsync();
        var requests = View.Locator("[data-thread-message='request']");
        var answers = View.Locator("[data-thread-message='answer']");
        var before = await requests.CountAsync();
        var label = await HandStep.GetAttributeAsync("data-step");

        // The agent chosen answers what is written in the thread.
        await View.Locator("[data-thread-agent]").SelectOptionAsync("web");
        await View.Locator("[data-thread-text]").FillAsync("où en est le pied de page ?");
        await View.Locator("[data-thread-send]").ClickAsync();
        await Expect(requests).ToHaveCountAsync(before + 1);
        await Expect(answers.Last).ToHaveAttributeAsync("data-thread-pending", "false", new() { Timeout = 20_000 });
        await Expect(answers.Last.Locator(".pv-who")).ToHaveTextAsync("Web");
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 20_000 });

        // The microphone of the thread: Jarvis listens, and what is said goes to the thread, for the task named.
        await View.Locator("[data-thread-speak]").ClickAsync();
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Listening");
        await Page.Locator("#phrase-text").FillAsync($"For task {label![1..]}, yes, do it like that", new() { Force = true });
        await Page.Locator("#say-text").DispatchEventAsync("click");
        await Expect(requests).ToHaveCountAsync(before + 2, new() { Timeout = 20_000 });
        await Expect(requests.Last.Locator("[data-thread-tag]")).ToHaveTextAsync(label);
        await Expect(requests.Last).ToContainTextAsync("yes, do it like that");
        await Expect(requests.Last).Not.ToContainTextAsync("For task");
        await Expect(answers.Last).ToHaveAttributeAsync("data-thread-pending", "false", new() { Timeout = 20_000 });
    }

    // Work item stage2/33-project-thread-and-archives: the thread of the project (ADR 0026, section 2).
    [Test]
    public async Task The_thread_of_the_project_tells_what_moves_in_its_subjects_and_is_a_conversation_of_its_own()
    {
        await PressAsync("#hand-session-work");
        await Orb.DblClickAsync();
        await View.Locator($"[data-rail='{General}']").ClickAsync();
        await View.Locator("[data-project-thread-open]").ClickAsync();
        var centre = View.Locator("[data-subject-thread='_project']");
        await Expect(centre).ToHaveCountAsync(1);
        await Expect(centre.Locator("[data-project-thread-note]")).ToBeVisibleAsync();
        await Expect(centre.Locator("[data-steps]")).ToBeHiddenAsync();

        // A word when a subject moves, with the name of the subject.
        var moved = centre.Locator("[data-thread-line='Opened']").Filter(new() { HasTextString = HandTitle });
        await Expect(moved.Locator("[data-thread-subject='kazo-bar']")).ToHaveCountAsync(1);

        // Written there, a message is answered there and does not show in the thread of a subject.
        var requests = View.Locator("[data-thread-message='request']");
        var before = await requests.CountAsync();
        await View.Locator("[data-thread-text]").FillAsync("où en est le projet ?");
        await View.Locator("[data-thread-send]").ClickAsync();
        await Expect(requests).ToHaveCountAsync(before + 1);
        await Expect(View.Locator("[data-thread-message='answer']").Last).ToHaveAttributeAsync("data-thread-pending", "false", new() { Timeout = 20_000 });
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 20_000 });

        // The link opens the subject.
        await moved.Locator("[data-thread-subject='kazo-bar']").First.ClickAsync();
        await Expect(View.Locator("[data-subject-thread='kazo-bar']")).ToHaveCountAsync(1);
        await Expect(View.Locator("[data-thread]")).Not.ToContainTextAsync("où en est le projet ?");
    }

    [Test]
    public async Task The_thread_opens_on_its_last_line_and_follows_new_lines_unless_the_user_reads_higher_up()
    {
        // A short window and a few sessions: the thread of the subject is taller than its place.
        await Page.SetViewportSizeAsync(1280, 640);
        for (var session = 0; session < 4; session++)
        {
            await PressAsync("#hand-session-work");
            await PressAsync("#hand-session-end");
        }

        await Orb.DblClickAsync();
        await View.Locator($"[data-rail='{General}']").ClickAsync();
        await View.Locator("[data-subject='kazo-bar']").ClickAsync();
        var thread = View.Locator("[data-thread]");
        var lines = thread.Locator("li");
        Assert.That(await thread.EvaluateAsync<bool>("list => list.scrollHeight > list.clientHeight + 40"), Is.True, "the thread must be taller than its place");
        await UntilAsync(() => AtBottomAsync(thread), "the thread must show its last line");

        // The user reads higher up: a new line does not pull them down, a button says it came.
        await thread.EvaluateAsync("list => list.scrollTop = 0");
        await UntilAsync(async () => await thread.EvaluateAsync<double>("list => list.scrollTop") == 0, "the thread must be at its top");
        var count = await lines.CountAsync();
        await PressAsync("#hand-session-work");
        await Expect(lines).Not.ToHaveCountAsync(count);
        var newLines = View.Locator("[data-thread-new]");
        await Expect(newLines).ToBeVisibleAsync();
        Assert.That(await thread.EvaluateAsync<double>("list => list.scrollTop"), Is.EqualTo(0));

        // The button brings the user to the last line; from there, the thread follows.
        await newLines.ClickAsync();
        await Expect(newLines).ToBeHiddenAsync();
        await UntilAsync(() => AtBottomAsync(thread), "the thread must show its last line");
        count = await lines.CountAsync();
        await PressAsync("#hand-session-end");
        await Expect(lines).Not.ToHaveCountAsync(count);
        await UntilAsync(() => AtBottomAsync(thread), "the thread must show its last line");
        await Expect(newLines).ToBeHiddenAsync();
    }

    private static async Task UntilAsync(Func<Task<bool>> condition, string what)
    {
        for (var tries = 0; tries < 50; tries++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail(what);
    }

    private static Task<bool> AtBottomAsync(ILocator list) =>
        list.EvaluateAsync<bool>("list => list.scrollHeight - list.scrollTop - list.clientHeight <= 2");

    // Renaming, archiving and removing a subject (ADR 0026, section 11).
    [Test]
    public async Task A_subject_is_renamed_put_in_the_archives_taken_back_and_removed_when_it_has_no_task()
    {
        await Orb.DblClickAsync();
        await View.Locator($"[data-rail='{General}']").ClickAsync();
        var name = "Courriels " + Guid.NewGuid().ToString("N")[..6];
        await View.Locator("[data-subject-new]").ClickAsync();
        await View.Locator("[data-subject-new-name]").FillAsync(name);
        await View.Locator("[data-subject-new-create]").ClickAsync();
        var title = View.Locator("[data-subject-title]");
        await Expect(title).ToHaveTextAsync(name);
        var key = await View.Locator(".pv-centre").GetAttributeAsync("data-subject-thread");
        var row = View.Locator($"[data-subject='{key}']");

        // Renamed: the title and the row follow; the key of the subject does not change.
        await View.Locator("[data-subject-rename]").ClickAsync();
        await View.Locator("[data-subject-rename-name]").FillAsync(name + " bis");
        await View.Locator("[data-subject-rename-save]").ClickAsync();
        await Expect(title).ToHaveTextAsync(name + " bis");
        await Expect(row).ToContainTextAsync(name + " bis");
        await Expect(View.Locator("[data-subject-rename-name]")).ToHaveCountAsync(0);

        // In the archives: it leaves the active subjects and is found under « Archives ».
        await View.Locator("[data-subject-archive]").ClickAsync();
        await Expect(View.Locator("[data-subject-archived]")).ToHaveCountAsync(1);
        await Expect(View.Locator("[data-archives]").Locator($"[data-subject='{key}']")).ToHaveCountAsync(1);
        await View.Locator("[data-subject-restore]").ClickAsync();
        await Expect(View.Locator("[data-archives]")).ToHaveCountAsync(0);
        await Expect(row).ToHaveCountAsync(1);

        // Removed, after a second click: a subject that has no task only.
        await View.Locator("[data-subject-remove]").ClickAsync();
        await Expect(row).ToHaveCountAsync(1);
        await View.Locator("[data-subject-remove-confirm]").ClickAsync();
        await Expect(row).ToHaveCountAsync(0);
    }

    // A message written while Jarvis speaks (the end of a session is announced) waits and is sent by itself.
    private async Task WriteAsync(string message)
    {
        var text = View.Locator("[data-thread-text]");
        await text.FillAsync(message);
        await View.Locator("[data-thread-send]").ClickAsync();
        await Expect(text).ToHaveValueAsync(string.Empty);
        await Expect(View.Locator("[data-thread-kept]")).ToHaveCountAsync(0, new() { Timeout = 60_000 });
    }

    private Task PressAsync(string button) => Page.Locator(button).DispatchEventAsync("click");

    private async Task RestoreAsync()
    {
        // The tasks, the projects and what the view shows live in the host, not in the page.
        await CloseDialogsAsync();
        await PressAsync("#hand-session-stop");
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 20_000 });
        await Page.ClickAsync("#open-settings");
        await Settings.Locator("[data-settings-page='Projects.Catalog']").ClickAsync();
        await Expect(Settings.Locator("[data-project-add-name]")).ToBeVisibleAsync();
        var projects = Settings.Locator("[data-project-remove]");
        for (var left = await projects.CountAsync(); left > 0; left--)
        {
            await projects.First.ClickAsync();
            await Expect(projects).ToHaveCountAsync(left - 1);
        }

        await CloseDialogsAsync();
        if (await View.CountAsync() == 0)
        {
            await Orb.DblClickAsync();
        }

        await View.Locator("[data-rail='_all']").ClickAsync();
        await CloseDialogsAsync();
    }

    private async Task CloseDialogsAsync()
    {
        if (await Settings.CountAsync() == 1)
        {
            // The settings window remembers its page; the next test starts on the first one.
            await Settings.Locator("[data-settings-page='Settings.Language']").ClickAsync();
        }

        var dialogs = Page.Locator(".dialog-layer");
        for (var open = await dialogs.CountAsync(); open > 0; open--)
        {
            await dialogs.Last.Locator(".dialog-close, [data-window-close]").ClickAsync();
            await Expect(dialogs).ToHaveCountAsync(open - 1);
        }
    }
}
