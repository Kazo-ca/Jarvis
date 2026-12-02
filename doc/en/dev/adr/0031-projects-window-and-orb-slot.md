# ADR 0031: the window of the projects view, its status bar and the place of the orb

## Status

Accepted by Benoit on 2026-12-01 (work item `stage2/34-projects-view-look-adr`), from his three answers.
The points marked "provisional" are application choices he can change.

- **Source:** message from Benoit of 2026-12-01 about the screenshot of the view: it "does not look much
  like the mockup … things and design are missing … when the window is open, the orb of Jarvis has its
  place in the screen", then his answers: "the floating orb is hidden or closed. It has a container inside
  the project window. The project window is a real window (maximize / restore, minimize and close) but with
  a custom style"; the status bar of the mockup, "but the Windows taskbar is visible"; the seven work items
  of the plan.
- **Completes:** [ADR 0026](0026-projects-subjects-and-their-threads.md), section 7 (the layout), whose mockups
  stay the reference for the look; [ADR 0027](0027-orb-gestures.md) (the gestures also hold for the orb
  shown in the view).
- **Replaces:** provisional choice 1 of work item 24 ("an ordinary window, with its title bar; not the
  status bar of the mockup").
- **Does not decide:** the behaviour of threads, tasks and subjects (ADR 0026); the view on the phone.

## Context

The view as built has the functions of ADR 0026 but not the look of the mockups: an ordinary Windows window
titled "Projects", no status bar, panels with no frame, and the orb stays in its floating window, which
covers a corner of the view. On Windows, the orb and the view are two windows; a slice cannot call the orb
slice (ADR 0002).

## Decision

### 1. A real window, in the style of Jarvis

- The view stays a Windows window: it is in the taskbar and in Alt+Tab, it maximizes, restores, minimizes,
  closes, resizes by its edges and snaps (Win+arrows).
- It no longer has the frame or the title bar of Windows. Its status bar (section 2) is its title bar: the
  window is moved by dragging it, a double click maximizes or restores it, and it carries on the right three
  buttons in the style of Jarvis: minimize, maximize / restore, close.
- It opens maximized. Maximized, it takes the work area of the screen: **the Windows taskbar stays
  visible**. There is no exclusive full-screen mode.
- The kernel asks for it through `DialogRequest`: a window "with no system frame", whose component draws
  the bar. A kernel contract gives the component the three commands of its window and its state (maximized
  or not). The other windows of Jarvis (settings, conversation) do not change.
- **Provisional:** Escape does not close the view (one writes in it; a key must not make it vanish). It
  closes by its button, by Alt+F4 and by a double click on the orb (section 3).

### 2. The status bar

From left to right, as on the mockups:

- "J.A.R.V.I.S", the state of the assistant (at rest, listening, thinking, speaking, interaction required,
  fault) with its colour, the wake word on or off, the local model in use;
- the number of projects, the number of open Claude Code sessions, the cloud spend of the month over its
  cap (ADR 0020), the date and the time;
- the access to the settings, then the three buttons of the window.

A piece of information whose service is missing in a host is not shown (no invented value).

### 3. The place of the orb

- The view has a container for the orb, in the header of the centre panel, left of the title. On "All
  projects" and "To handle", which do not have that header, the container is left of their band.
- While the window of the view is open and not minimized, **the floating orb is hidden** and the orb is
  drawn in that container: same state, same badge, same quality (ADR 0011), same gestures (ADR 0027).
- When the view is closed or minimized, the floating orb comes back, at its place and only if the user had
  not hidden it themselves. Hiding the orb for the view does not change its "shown or hidden" setting.
- Kernel contracts: the orb slice declares the component that draws it (a `Type`, as for `DialogRequest`);
  the view "holds" the orb through a host contract, which hides the floating window as long as it is held.
  The view does not reference the orb slice.
- **Provisional:** a double click on the orb of the view closes the view (the gesture that opens it closes
  it); the left click and the right click do what they do on the floating orb.
- **Provisional:** if another application comes in front of the view without it being minimized, the
  floating orb does not come back; the wake word and the hotkey stay available.

### 4. The look

Mockups 2, 3 and 4 of ADR 0026 (`design/prototypes/projects-*.html`) are the reference: background, grid,
panels with marked corners, labels, cards. Mockup 1 (`projects-rail`) predates the four levels and only
holds for the rail and the panel. What the mockup shows with no source today (attachment of a message,
percentage of a session, favourite) is not built.

### 5. In the hosts

- **Windows:** WPF window with no system frame, with its resize borders, maximized on the work area; the
  zone that moves the window is declared by the page (non-client region of WebView2). **To check on
  Benoit's PC:** moving by the bar, snapping, several screens with different scales.
- **Test Web:** the view keeps its overlay; the window buttons are simulated there, and the orb of the home
  page is hidden while the view is open.
- **Mobile:** nothing changes.

## Consequences

- `DialogRequest` gains the choice of the frame; the kernel gains the contracts of the window and of the
  held orb.
- The `Projects/View` slice draws the status bar: it reads the state of the assistant, the model, the
  sessions and the spend through the kernel.
- Two orbs never run at the same time: the one of the floating window is stopped when it is hidden.
- The end-to-end tests keep their selectors; they gain the bar, the buttons and the held orb.
- The screenshots of `design/screenshots` are taken again in French, on demonstration data close to the
  mockups.
