# Projects view

Work item `stage2/24-projects-view`. Decision: [ADR 0026](adr/0026-projects-subjects-and-their-threads.md),
sections 3, 5, 7 and 8; [ADR 0027](adr/0027-orb-gestures.md) for the double click. This first work item
**reads** the task board and the catalog of projects. Work item `stage2/26-subject-thread-writing` adds
writing in the thread of a subject (section 4).

![A project, its subject, the band of tasks and the thread of a task](../../../design/screenshots/projects-subject.png)

## What the user sees

- **A double click on the orb** opens the view, over the whole screen on Windows. It opens again where the
  user left it, as long as Jarvis runs.
- **The rail**, on the left: ◆ "To handle" with the number of tasks that wait, ▦ "All projects", one entry per
  project (two letters and its number that waits), 💬 "General", and "+" which opens the "Projects" page of the
  settings.
- **"To handle"** lists the tasks that wait for the user, all projects together, the oldest first. A click
  opens the project, the subject and the thread of the task.
- **"All projects"** shows one card per project: what waits, up to three tasks in progress with the progress of
  their sub-tasks, the last word. A folder where a session works with no project has its card, which opens the
  "Projects" page.
- **The panel of the project**: its folder, the thread of the project (the last word of its subjects), the
  active subjects with their done / in progress / planned bar, then the subjects ended in the last seven days.
- **At the centre**, the subject: the path Project › Subject, the band of tasks numbered `T1`, `T2`… (✓ done,
  ● in progress, ○ planned, ✕ stopped; amber when it waits), the sub-tasks of the tasks in progress on one
  line, then the thread of the subject. "Show all" unfolds the band beyond six tasks; a task in progress always
  stays visible.
- **On the right**, the thread of the open task (status, who works, duration, summary, read-only sub-tasks,
  messages, files written, full log on request, folder); otherwise "Find", which searches the titles and the summaries of the tasks of the project.

## Where the projects, the subjects and the tasks come from

`ProjectsOverview.From(tasks, catalog)` is a pure function, with no clock and no storage.

| Level | Rule |
| --- | --- |
| Project | The one of the catalog that holds the folder of the task (`IProjectCatalog.OwnerOf`). Every project of the catalog is shown, even with no task |
| General | Built-in project, always last: any task whose folder belongs to no project |
| Subject | In a project: the topic of the task (`WorkTask.Topic`, so the branch). In General: the project key of the task (the repository or the name of the folder), otherwise its topic |
| Task | A task of the board with no parent task, numbered in the order of creation in its subject |
| Sub-task | A task whose parent task exists; never a task of the subject |

`Pending` is "planned", `Done` "done", `Abandoned` "stopped", everything else "in progress". A subject is ended
when all its tasks are done or stopped.

**The thread of the subject** mixes, oldest first, computed lines (one when each task starts, one when it
ends with its summary, one when it waits for the user) and the messages written in the thread.

## Writing in the thread of a subject

Work item `stage2/26-subject-thread-writing` (ADR 0026, section 4).

- Under the thread, an input line. The message leaves as an ordinary typed request (`TextSubmitted`), with
  the address of the thread: `ThreadAddress(Project, Subject, Task, TaskLabel, TaskTitle)`.
- **`T3> oui, on fait comme ça`** answers the task `T3` of the subject (`SubjectAnswer.Parse`): the prefix is
  removed, the message carries the tag `T3` in the thread and also shows in the thread of the task. A task the
  subject does not have is refused and the text stays in the input.
- **Who answers.** In a project of the catalog, the "Projet" agent receives the request directly, with no
  hand-over, with the folder and the memory of the project, and one line that names the subject (and the task,
  with its title). In General, the Jarvis agent answers as in the conversation window, with the same line.
- **Where it is kept.** The turn goes to the journal of the conversation with its address
  (`ConversationTurn.Thread`). `ISubjectThreads` (kernel), held by the `Conversation/Dialogue` slice, gives the
  turns of a thread; the view does not reference the conversation. The same turn therefore also shows in the
  conversation window.
- **While Jarvis listens, thinks or speaks** (Benoit's decision of 30 November 2026), the message is
  **kept**: it shows at the end of the thread, dimmed, with "waiting: sent as soon as Jarvis is done" and
  "Take back". `KeptMessages` (a singleton of the slice) sends the oldest one each time Jarvis comes back to
  rest, in the order they were written; a message leaves the list only once its turn started, so an
  announcement that takes the rest before it does not lose it. At most 20 messages wait. The list lives in
  memory: a message that still waits when Jarvis closes is lost.

## Speaking in a thread and choosing the agent

Work item `stage2/32-speak-in-thread` (ADR 0026, sections 4 and 7; Benoit's request of 30 November 2026).

- **"Speak".** Next to "Send", a button starts listening for this thread: `ActivationRequested` carries the
  address of the thread (`Thread`), the state machine puts it on `TurnStarted`, and the conversation files the
  spoken turn in this thread, with its answer. Saying "Hey Jarvis" or clicking the orb stays a turn with no
  thread.
- **"Pour la tâche 3, …"** said in a thread is worth `T3>` written (`SpokenTask.Parse`, slice
  `Conversation/Dialogue`): "pour la tâche 3", "à la tâche trois", "for task 3", "to task three"; the number
  in digits or in words from one to ten. The prefix is removed, the message carries the tag `T3`. The
  conversation asks `ISubjectTasks` (kernel) for the task, held by the view (`SubjectTasks`): the same numbers
  as the band. A task the subject does not have: the whole sentence goes to the subject.
- **Choosing the agent.** A list before the input: "Agent of the thread" (default) or an agent of the
  catalog. The identifier goes in the address (`ThreadAddress.Agent`); the agent chosen answers in place of
  the agent of the project or of Jarvis, for what is written as for what is said. An agent that no longer
  exists changes nothing. The name of the agent that answered is shown before the answer.

## The thread of the project

Work item `stage2/33-project-thread-and-archives` (ADR 0026, section 2; Benoit's request of 30 November 2026).

![The thread of a project](../../../design/screenshots/projects-thread.png)

- "Open", in the "Thread of the project" block of the panel, puts the thread of the project in the centre, in
  place of the thread of a subject. It has no band of tasks.
- **What it shows.** The start, the wait and the end of each task of **all** the subjects of the project, each
  line preceded by the name of its subject: a click on that name opens the subject, a click on `T3` opens the
  task in its subject. And what was written or said to the project, with the answers.
- **A conversation of its own.** The input, "Speak" and the choice of the agent are the same as in a subject.
  The address is `ThreadAddress(Project, "_project")` (`ThreadAddress.ProjectThread`, kernel). The "Projet"
  agent answers (Jarvis in General), with the folder and the memory of the project and one line that says this
  is the thread of the project. A message written there does not show in the thread of a subject.
- A work handed to Claude Code from this thread belongs to no subject made by hand: it takes the subject of
  its branch, like a session started elsewhere.
- `T3>` and "pour la tâche 3" are worth nothing here: the thread of the project has no tasks of its own.

## Renaming, archiving, removing a subject

Same work item (ADR 0026, section 11). Under the title of a subject:

- **Rename.** Any subject that has a name (not "No subject"). The name given is kept in the settings
  (`ProjectsViewOptions.Marks`, one `SubjectMark` per subject changed); the key of the subject, its branch and
  its tasks do not change. An empty name gives it back its own name.
- **Archive.** A subject with no task in progress. It leaves the active and ended subjects and is found under
  "Archives · N", folded at the bottom of the panel; "Restore" takes it out. An archived subject whose task
  starts again comes back by itself among the active subjects.
- **The archives also show** the subjects that ended more than 7 days ago, which were shown nowhere any more.
- **Remove.** Only a subject made by hand that has no task, after a second click. What was written in its
  thread stays in the conversation, but is no longer shown in the view.

## Answering the session of a task (`T3>`)

Work item `stage2/27-answer-task-session` (ADR 0026, section 4; Benoit's answers of 23 November 2026). When
the message answers a task (`T3> …`), the conversation first asks
`IClaudeTasks.ContinueAsync(task, message, language)`:

| The task | What happens | What Jarvis says in the thread |
| --- | --- | --- |
| Session started by Jarvis, over (done or blocked) | The session is **resumed** with the message (`claude --resume <session>`), in the same folder, with the usual budget and cap. The same task goes back to "in progress" (`TaskChange.Reopen`), then ends like any other | "I am handing your answer to the Claude Code session of …" |
| Session started by Jarvis, still running | The answer is **kept** (at most 10 per session): in headless mode a session reads no message before it is done. When its work is **done**, it is resumed with the answers kept, in order, separated by an empty line. Stopped or blocked, it is not started again: the log of the task says the answers were not handed over | "The Claude Code session of … still works. I keep your answer and hand it over as soon as it is done." |
| Session started by hand (hooks) | Nothing: it is not a session of Jarvis | It cannot write to it; the message stays in the thread |
| Unknown session, folder no longer allowed, too many sessions, cap reached, Claude Code not found | Nothing | The cause |
| Another task (not a Claude Code session) | — | The local agent answers, as for a message to the subject |

In the first four cases no model is called: the sentence is fixed, the turn is kept with its address and a
hand-off entry to "Claude Code" (failure `NotContinued` when nothing is resumed nor kept; `ClaudeTaskOpening.Kept` says an answer is kept). The message leaves **word
for word**, with no summary and no reminder of the project memory: the session already has its context. The
end of the resumed session is announced like the end of a new one.

Deviation: the task board never brought back a task that was over (ADR 0013). `TaskChange.Reopen` allows it,
asked only by `ClaudeTaskRunner` once the session runs again; a late hook still cannot. A resume that does not
start leaves the task as it ended.

## Offering to make a project of a subject of General

Work item `stage2/28-general-project-offer` (ADR 0026, sections 6 and 11, point 3).

- In the panel of "General", one card per subject that took **4 tasks or 30 messages in 7 days**
  (`ProjectOffer.For`, a pure function). It proposes a name (the one of the subject, editable) and a folder
  (the one most of its tasks work in) and says that the subject, its tasks and their threads are moved.
- **Create** calls `IProjectCatalog.CreateAsync(name, folder)` and opens the new project. **Change the
  folder** opens the "Projects" page. **Later** hides the offer for 7 days. **Refuse** never offers it again
  for this subject. Jarvis never creates a project by itself.
- A subject none of whose tasks has a folder is not offered: there is nowhere to make the project.
- The thresholds and the answers are in the settings section `Projects.View` (`ProjectsViewOptions`:
  `OfferTasks`, `OfferMessages`, `OfferDays`, `LaterDays`, `Refused`, `Later`).
- They are set on the **"Projects view"** page of the settings (`ProjectsViewPage`, right after "Projects";
  Benoit's decision of 30 November 2026): tasks (1 to 1000), messages (1 to 10000), days counted and days of
  "Later" (1 to 365). A value out of range changes nothing and the page says so. The page also lists the
  refused offers; "Offer again" forgets one.

**What is "moved".** The tasks follow by themselves: a task belongs to the project that holds its folder. The
messages keep the address they were written at; `ThreadHomes.HomeOf` says where to show them:

1. an answer to a task (`T3>`) is shown in the subject where that task is;
2. a message to the subject stays where it was written as long as that subject exists;
3. when the tasks of a subject of General left for a project, the message goes with the task that was the
   newest when it was written (the oldest one when it comes before them all).

Kernel: `IProjectCatalog.CreateAsync`, `ISubjectThreads.All`.

## "+ New subject"

Work item `stage2/29-new-subject` (ADR 0026, section 11, point 2).

- Under the active subjects of a project (and of "General"), "+ New subject" asks for a name. The subject
  exists at once, with no task, with its thread: one writes in it and the agent of the project answers.
- It is kept in the settings `Projects.View` (`UserSubject`: project, key `subject:<name>`, name, date). The
  key comes from the name, without accents, and stays unique in the project.
- **Its tasks.** A work handed to Claude Code from the thread of a subject of a project becomes a task of
  that subject: `ClaudeTaskRequest.Topic` carries the key of the subject, and the task is created with it.
  This holds for every subject of a project, not only those made by hand. In "General", the subject of a
  session stays its folder.
- A subject made by hand stays open while it has no task; afterwards it ends like the others, when all its
  tasks are done or stopped.

## The files and the log of a task

ADR 0026, section 5. The thread of a task shows **the files it wrote** and, on request, its **full log**.

- The log is kept by who does the work. Today: `ClaudeTaskRunner`, for the Claude Code sessions **started by
  Jarvis**. It notes the start (and every resume), every tool used with what it works on
  (`Write C:\src\bar\NOTES.md`, `Bash dotnet test`), every file once written, a tool that fails or is refused,
  what the session says at the end of a turn, and the end.
- A file is listed only after a write that **succeeded** (`Write`, `Edit`, `MultiEdit`, `NotebookEdit`): a
  refused write writes nothing. Files created by a `Bash` command are not known.
- The log **never keeps the content** written nor the result of a tool: only the tool and its target. A line
  is at most 500 characters, on one line; a text that looks like a secret (`SecretShapes`) is replaced by
  `[…]`. A log stops at 500 lines.
- It lives in the collection `Tasks.Log` of `jarvis.db`, on this computer only, and it is erased when its task
  leaves the board.
- A session started **by hand** has no log: its hooks tell its state, not its tools. The thread of the task
  says so.
- On screen: "Files written" (each file once, path from the folder of the task), then "Full log (N)" which
  unfolds the lines with their time, and "Fold".

| Element | Where | Role |
| --- | --- | --- |
| `ITaskLog`, `TaskLogEntry`, `TaskLogKind` | kernel, `Tasks/` | The contract: add a line, read the log of a task |
| `TaskLog` | slice `Tasks/Journal` | The log in `jarvis.db`: limits, mask, erasing |
| `ToolNote` | slice `ClaudeCode/Launch` | What is kept of a tool: its name, its target, the file written |

The folder of the slice is named `Journal` and not `Log`: `.gitignore` leaves out every `log/` folder.

## Look

The look of the view follows the mockups of ADR 0026 ([ADR 0031](adr/0031-projects-window-and-orb-slot.md),
section 4): night-blue background with a grid, panels with marked corners, labels in small spaced capitals,
task labels filled and coloured by state (green done, cyan in progress, amber waiting). Everything is in
`ProjectsView.razor.css`; the corners of the panels are background layers, with no added element. Done in
work item 35: the common look. Left: the missing elements of the panel, the
centre, the right column and "All projects" (38 to 40).

## The window and its status bar

Work item 36 (ADR 0031, sections 1 and 2). The view asks for a window "with no system frame"
(`DialogRequest.OwnFrame`) and draws its bar, `ProjectsStatusBar`: "J.A.R.V.I.S", the state of the assistant
in the colour of the orb, the model of the first provider, the number of projects, the number of Claude Code
sessions, the cloud spend over its cap (amber at 80 %), the date and the time, the settings, then minimize,
maximize / restore and close. Pressing the bar moves the window, a double click maximizes or restores it.
The commands go through the kernel contract `IWindowFrame`; closing through `IDialogService`.

- **Windows:** `DialogWindow` keeps the system frame (the window maximizes on the work area, so the taskbar
  stays visible, and it snaps) and `WindowChrome` removes what the system draws of it. A margin of 4 pixels
  around the page is used to resize; maximized, the margin goes away. Moving hands the press to the system
  (`WM_NCLBUTTONDOWN` on the title bar).
- **Test Web:** `OverlayDialogService` plays the frame: a minimized view is hidden and comes back when it is
  asked for again, a restored view is smaller, nothing moves.

Provisional choices: the wake word is not in the bar (its setting belongs to another slice, a kernel contract
would be needed); the sessions are counted again every 30 seconds, with the time; the model shown is the one
of the first provider of the list.

## The orb in the view

Work item 37 (ADR 0031, section 3). The header of the project panel (top right), or the band of "All projects"
and "To handle", has a place for the orb. ADR 0031 put it in the header of the centre panel; the maintainer
moved it to the project panel on 2026-12-01, on the capture of work item 37. While the window of the view is open and not minimized, the view "holds"
the orb (`IOrbDock.Hold`, kernel): the host hides its floating orb without touching the "shown or hidden"
setting, and the view draws the component the orb slice declares (`OrbFace`, a `Type`; the view does not
reference that slice). Minimized or closed, the view gives the orb back.

A double click on the orb of the view closes the view: `ProjectsViewOpener` closes the window when it is
already on the screen and the host can hold the orb; minimized, it brings it back.

Provisional choices: the orb of the view is 7 rem (112 px) wide, smaller than the floating orb; if another
application comes in front of the view, the floating orb does not come back.

## The project panel and the centre

Work item 38, after mock-up 3.

- **Project panel.** The pill says "Agent:" and the name of the project. The card of the project thread has a
  "Project" chip, the time of the last move and its sentence in quotes, with who said it. Each subject has a
  coloured dot (amber when it waits, cyan when it works, green when it ended). "+ New subject" and "Archives"
  are at the foot of the panel, which stays at the bottom.
- **Centre.** Under the title, a line says "Subject · Thread of the subject · Started" and the time (the day
  too when it is not today). "Show all" is on the right of the title of the tasks. In the thread, a centred
  line says the day when it changes, and the time after more than an hour of silence. The messages of the user
  carry their name: the one of the "Projects view" page (`ProjectsViewOptions.UserName`), else the one of the
  Windows session. The input is one field: the microphone ("Speak") on the left, the agent that answers and
  "Send" on the right.

The repository, the branch (work item 44) and the PR of a subject (work item 47, ADR 0033) are described in
"Finishing the view".

Provisional choices: a blank name takes the one of the Windows session; an hour of silence makes a time line;
the pill of the agent carries the name of the project, because a single "Project" agent serves every project
(ADR 0025).

## The right column

Work item 39, after mock-up 3.

- **Thread of a task.** A header ("Thread of the task", "× Close", the title, the coloured state), then one
  card per part: summary, sub-tasks, files (with their count), messages of the task, log, folder. The foot
  stays at the bottom of the column: "Full log" and "↩ Back to the subject".
- **Find.** When no task is open: the field, four filters (All, In progress, Waiting, Done), then the results
  day by day, each with its coloured dot and its time. Ctrl+K leads there from the whole view, and closes the
  thread of a task first.

Provisional choices: mock-up 4 shows no right column when no task is open; "Find" stays there, because the
search has no other place. Ctrl+K is heard by the view itself, not by Windows: the view must have the focus.

## All projects and To handle

Work item 40, after mock-up 2.

- **All projects.** Each card carries the sign of the project (its two letters), its name, its folder, pills
  (what waits in amber, what is in progress, what is done), the tasks in progress with one square per
  sub-task, then "Thread" with the time and the last sentence. A sort by activity or by name; "General" stays
  last. The card of a folder with no project has the buttons "Assign to a project" and "Make a project"; a
  dashed card makes a "New project". The three lead to the "Projects" page.
- **To handle.** The right column of "All projects", and the page of the rail: one card per task that waits,
  with its state, since when, its project and its subject, and "See" which opens its thread.
- **Offer of General.** The card of the panel carries the header "Jarvis suggests".
- **Days.** The days (status bar, thread, Find) are written in the language of the assistant.
- **Captures.** `design/screenshots/capture.cjs` switches to French, gives the user a name and adds two
  projects before taking the pictures.

Not done: the errors in "To handle", the view only knows what waits. What came next is in "Finishing the
view".

## Finishing the view

Work items 41 to 44, what was left after work item 40.

- **The thread follows what is written** (work item 41). The thread of a subject opens on its last line. A
  new line scrolls it down as long as the user is at the bottom; if they scrolled up to read, the thread does
  not move and a "New lines" button shows at the foot of the thread, which brings them back down. A small
  script (`ProjectsView.razor.js`) watches the list: no timer, nothing per frame.
- **Allow and Refuse in "To handle"** (work item 42). The open request for agreement (ADR 0023) has its
  buttons on the card of the task that asks it, with the sentence of the request, and that card comes first.
  A click there is a click on the PC, the same channel as the confirmation window and the fan. The task that
  asks counts in "To handle" and in the badge of the rail even when its status does not say yet that it
  waits; a request no task asks (a tool of the conversation) has its own card.
- **The offer in the thread of the subject** (work item 43, mock-up 4). The panel of "General" says it in a
  few words ("You work a lot on … Make a project of it?") with "Create the project", "Later" and "No".
  "Create the project" opens the subject: at the foot of its thread, a `*` line of Jarvis says why, then the
  large card "Create a project from this subject" carries the name, the folder, what will be moved, and
  "Create the project", "Change the folder", "Later".
- **Repository and branch** (work item 44, mock-up 3). The task board already knows the repository (the
  `origin` of the folder of a session, read in `.git` without running Git) and the branch of each task. The
  panel shows beside the folder the repository most tasks of the project work in (`owner/name` on GitHub).
  The centre says "Branch" and its name under the title of the subject. In the panel, a subject carries its
  branch on the right when its name does not already say it (a renamed subject, a subject of "General").
- **The PR of a subject** (work item 47, [ADR 0033](adr/0033-subject-pull-request-through-gh.md)). Kernel
  contract `IPullRequests`; the Windows host starts `gh pr list --repo <owner>/<name> --head <branch> --state
  all` (adapter `GhPullRequests`, answer kept 5 minutes, 10 seconds at most) with the user's sign-in, no token
  kept by Jarvis; the Web host has `SimulatedPullRequests` and the `#hand-session-branch` button. Only
  `github.com` repositories are asked, once per repository and branch while the view is open. The panel shows
  "PR 62" on the right of the subject (in place of the branch); the centre, "PR 62 · open" beside the branch,
  with the title of the PR as a tooltip. Without `gh`, nothing is shown.
- **Captures** (work item 45). `capture.cjs` shows the offer in the thread and takes
  `projects-attention-decision.png` (the request for agreement on its card, the confirmation window hidden for
  the picture). The card of "To handle" is no longer a button (it holds buttons): its width counts its
  padding (`box-sizing`).

## Slice `Projects/View`

| File | Role |
| --- | --- |
| `ProjectsOverview` | Projects, subjects, tasks, lines of the thread, from the board and the catalog |
| `ProjectsViewState` | Entry of the rail, open subject and task; kept in memory |
| `ProjectsViewOpener` | Answers `ProjectsViewRequested`: opens the window `Projects.View` |
| `ProjectsView` | The Razor component, its CSS and its texts |
| `SubjectAnswer` | The prefix `T3>` of a message |
| `ProjectOffer`, `ProjectsViewOptions` | The offer to make a project, its thresholds, the refusals and the postponements |
| `ThreadHomes` | In which subject a message is shown today |
| `UserSubject` | A subject made by the user, and its key |
| `KeptMessages` | The messages written while Jarvis is busy, sent at rest |
| `ProjectsViewPage` | The "Projects view" settings page: the thresholds of the offer |

Kernel: `IProjectCatalog.OwnerOf`; `DialogRequest.Maximized`, which the Windows host applies to the window and
the Web host turns into a wider layer. The slice references neither `Projects/Catalog` nor `Tasks/Board`: it
goes through `IProjectCatalog`, `ITaskBoard` and `SettingsWindowRequested`.

## Provisional choices of this work item

To be confirmed by Benoit:

1. (Replaced by ADR 0031, built in work item 36.) The view was an ordinary window opened maximized, with its
   title bar; not the status bar of the mock-up (model, sessions, spend, time).
2. It opens again on the last entry of the rail, forgotten when Jarvis stops; the first time on "All
   projects".
3. The name of a subject is the name of its branch; a task on the main branch goes to "No subject". No tag
   (PR, issue) and no chosen title yet.
4. In General, the tasks of one folder or repository make one subject.
5. "To handle" counts the tasks that wait. The badge of the orb counts the open requests for agreement: the
   two numbers may differ.
6. "+" and the card of a folder with no project open the "Projects" page of the settings.
7. "Find" searches the tasks of the open project only; no Ctrl+K.
8. (Replaced in work item 32: the agent is chosen in the thread.) The agent shown was always "Project"
   (ADR 0025: one project agent).
9. A message written in a thread is an ordinary turn of the conversation, tagged: there is no separate
   conversation per subject, and the conversation memory sees it like the others.
10. (Decided on 30 November 2026: the answer is kept and handed over at the end.) The end of the session is
    announced, then the session resumes with the answer: two end announcements for the same task. A resume
    that fails is told only in the log of the task.
11. (Built in work item 32.) No choice of the agent in the thread, and nothing by voice ("pour la tâche 3").
12. (Decided on 30 November 2026: a settings page.) The thresholds have their own "Projects view" page and
    not a block in the "Projects" page: that page belongs to another slice (`Projects/Catalog`).
13. "Later" means 7 days. "Change the folder" leads to the "Projects" page instead of a field in the card.
14. A message written to the subject of General (with no `T3>`) follows, once the project is created, the
    task that was the newest when it was written.
15. The offer is shown only in "General" (the panel and the thread of the subject); Jarvis does not say it aloud and the orb does not
    signal it.
16. (Built in work item 33.) A subject made by hand cannot be renamed or removed yet (the archives are not
    built); a subject of a
    project that was removed is no longer shown but stays in the settings.
17. A Claude Code session started **by hand** keeps the subject of its branch: only the works Jarvis starts
    from a thread take the subject of that thread.
18. The log of a task keeps the tool and its target, not the detail of the work (neither content written nor
    output of the commands); at most 500 lines of 500 characters per task.
19. A `Bash` command is noted whole in the log (cut at 500 characters), unless it looks like a secret.
20. The files of a task are a list of paths: no link to open them, no preview.
21. As long as the board keeps no task, the logs left are not erased (an empty board may be a board not read
    yet).
22. The agent chosen holds for every thread as long as Jarvis runs; it is forgotten when Jarvis stops.
23. The "Speak" button while Jarvis listens, thinks or speaks does what a click on the orb does (it cancels
    the listening or cuts the answer): what is said is not kept like a written message.
24. "Pour la tâche 3" is understood only at the start of the sentence, and only for a turn started by the
    "Speak" button of a thread: said after "Hey Jarvis", it is an ordinary sentence.
25. A number heard wrong (a task the subject does not have) is not refused aloud: the whole sentence goes to
    the subject.
26. In the thread of the project, "a word of the agent when a subject moves" is the line of the task board
    (start, wait, end), not a sentence written by a model.
27. The agent of the project does not receive the progress of the subjects in its request: it has its tools
    (Claude Code sessions, files) and the memory of the project.
28. The conversations of the subjects are not copied in the thread of the project: it shows what moves, and a
    click leads to the subject.
29. "Archives" gathers what the user archived and the subjects that ended more than 7 days ago; only the
    former have "Restore".
30. A subject that has tasks cannot be removed (its tasks are those of the board): it is archived.
31. Removing a subject does not remove what was written in its thread.

## Not built yet

- The log of a session started by hand, and the files created by a command (section 5).

## Not verified

- Nothing ran on Windows: the maximized window, the real double click and its delay.
- No real Claude Code session: the tasks come from the simulated sessions of the Web host. In particular,
  `claude --resume` with a message was never run for real from Jarvis.
- "Pour la tâche 3" was never said in a real microphone: what Whisper writes for this sentence (accents,
  punctuation, number in words) is known only from the tests on text.

## Tests

- Unit: `ProjectsOverviewTests` (grouping, numbers, thread, General, folder with no project);
  `SubjectAnswerTests` (prefix `T3>`); `ConversationEngineTests` (the "Projet" agent answers in the thread of a
  project, the line of the subject and of the task, the messages of a thread); `AssistantStateMachineTests`
  (the address follows the turn).
- Playwright: `ProjectsViewTests` (double click, session with no project, task that waits, project created
  from the view, message written in the thread of a subject and `T1>` to a session started by hand);
  `ClaudeTasksTests` (`T1>` resumes a session started by Jarvis that is over).
- `UserSubjectTests` (key, subject with no task, tasks of its key) and the Playwright scenario of the new
  subject (creation, message, work handed to Claude Code that becomes its task T1).
- `ProjectOfferTests` (thresholds, proposed folder, refusal, postponement, messages that follow the tasks) and
  the Playwright scenario of the offer (four sessions over, creation, thread that follows, "Later").
- Unit tests of the resume: `ClaudeTaskRunnerTests` (resume, session still running, session started by hand,
  resume that fails) and `ConversationEngineTests` (no model called, the sentence, the fallback to the local
  agent).

- `KeptMessagesTests` (sent at rest, waiting in order, taken back, a text not taken sent again, limit of 20)
  and the Playwright scenario of the message written while Jarvis listens; `ProjectsViewOptionsTests` and the
  scenario of the thresholds page; `ClaudeTaskRunnerTests` (answer kept then handed over, session stopped,
  limit of 10) and the Playwright scenario of an answer kept for a session that is stopped.
- Speaking and choosing the agent: `SpokenTaskTests` (the sentences understood or not), `SubjectTasksTests`
  (the number of the band), `AssistantStateMachineTests` (the activation carries the thread),
  `ConversationEngineAgentsTests` (spoken turn filed in the thread, task named, agent chosen) and the
  Playwright scenario "what is said from a thread".
- Thread of the project and archives: `SubjectMarksTests` (rename, archive, remove, order in the view,
  settings refused), `ConversationEngineAgentsTests` (request written in the thread of the project, work with
  no subject) and two Playwright scenarios (the thread of the project; a subject renamed, archived, restored,
  removed).
- Log: `TaskLogTests` (order, restart, cut, mask, limit, erased with the task), `ToolNoteTests` (what is kept
  of each tool), `ClaudeTaskRunnerTests` (the lines a session writes); the Playwright scenario of the new
  subject opens the thread of the task (file `NOTES.md`, log unfolded then folded, content never shown) and the
  one of the session started by hand checks "no log".
- Finishing: the Playwright scenario of the thread that follows (short window, thread scrolled up, "New
  lines"); the one of the request of a session allowed from its card in "To handle"; the one of the offer goes
  through the short card of the panel, then the large card of the thread. Unit: `ProjectsOverviewTests`
  (repository of a project, branch of a subject); `GhPullRequestsTests` (reading the output of `gh`, answer
  kept, `gh` missing); the Playwright scenario of the PR of a subject.

## Windows checks

1. Double click on the orb: the view opens maximized; a single click still starts listening after the delay.
2. Start Claude Code in a folder of a project: the task appears in the project, under the subject of its
   branch.
3. A permission is asked: the rail and "To handle" count it, a click opens the thread of the task.
4. The window with no frame (work item 36): it opens maximized and the Windows taskbar stays visible;
   nothing goes past the screen and no light edge shows; dragging the bar moves the window (and restores it
   if it was maximized), a double click maximizes or restores it; the edges resize it; Win+arrows snap it;
   minimize then double click on the orb brings it back maximized; the same on a second screen with a
   different scale.
5. The orb in the view (work item 37): when the view opens the floating orb goes away and the orb is in the
   header; it moves as the other one does (listening, speaking); minimizing or closing the view brings the
   floating orb back at its place; an orb hidden from the tray icon stays hidden after the view; right click
   on the orb of the view: the fan opens at the right place.
6. The PR of a subject (work item 47): with `gh` installed and signed in, a subject on a branch that has a PR
   shows "PR <n>" in the panel and "PR <n> · open" in the centre; without `gh`, nothing and no message; the
   log notes once that `gh` is missing.
