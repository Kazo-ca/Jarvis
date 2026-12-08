# ADR 0033: the PR of a subject, read through GitHub CLI

## Status

Accepted by Benoit on 2026-12-07 (work item `stage2/46-subject-pull-request-adr`), from his answer "1. a" to
the question "How does Jarvis find the PR of a subject?". The points marked "provisional" are application
choices he can change.

- **Source:** thread "Terminer la vue projets", 7 December 2026; answer A: "Through `gh` (GitHub CLI) if it is
  installed on your PC: Jarvis uses your existing sign-in and keeps no token".
- **Completes:** [ADR 0026](0026-projects-subjects-and-their-threads.md) (the projects view) and
  [ADR 0031](0031-projects-window-and-orb-slot.md) (its look, mock-up 3: "PR 62" beside a subject).
- **Does not decide:** opening the PR in a browser (ADR 0022 forbids driving the user's browser); the issues and
  the checks of a PR.

## Context

Mock-up 3 shows the PR of a subject ("PR 62") in the project panel. The repository and the branch of a subject
are already known: the registry of the Claude Code sessions reads `origin` and the branch in the `.git` folder,
without running Git (work item 44). The PR exists only on GitHub. Three ways: GitHub CLI (`gh`), the REST API
with a token kept by Jarvis, or no PR.

## Decision

### 1. GitHub CLI, with the user's sign-in

- Jarvis asks `gh` for the PR of a branch, when it is installed and signed in: `gh pr list --repo
  <owner>/<name> --head <branch> --state all --json number,title,state,url --limit 1`.
- Jarvis **keeps no token** and does not read the one of `gh`: it starts the program, which uses the sign-in
  the user made themselves (`gh auth login`).
- Only `github.com` repositories are asked. A subject with no branch (main branch, folder outside Git) has no
  PR.

### 2. Without `gh`, nothing changes

- `gh` missing, not signed in, or not answering: the view shows no PR, with no error message. The log of
  Jarvis notes it once.

### 3. A kernel contract

- The kernel holds the contract (`IPullRequests`); the implementation that starts `gh` is an adapter of the
  Windows host; the Web host has a simulated implementation for the tests. The `Projects/View` slice starts no
  program.

### 4. What the view shows

- In the panel, on the right of a subject: "PR 62" (in place of the branch, which the centre already says).
- In the centre, under the title of the subject: "PR 62" and its state (open, merged, closed), beside the
  branch.

### Provisional choices

1. An answer is kept 5 minutes per repository and branch; a failure too, so that `gh` is not started again at
   each drawing.
2. `gh` has 10 seconds to answer.
3. The newest PR of the branch is shown, whether open, merged or closed.
4. "PR 62" is a text, not a link.

## Consequences

- One more outbound connection: `gh` to `api.github.com`, only when the view shows a subject of a GitHub
  repository. It goes into the list of outbound connections of the acceptance.
- Nothing to set in Jarvis: installing and signing in `gh` is enough.
