# Screenshots

Screenshots of the application **as it is built**, not of the prototypes. They are taken on the Web host
(`src/Kazo.Jarvis.Web`), whose services are simulated: no model, no microphone, no real Claude Code session.
The root readmes show them. Take them again when a work item changes what they show.

```
dotnet run --project src/Kazo.Jarvis.Web
node design/screenshots/capture.cjs http://localhost:5180
```

The script switches the assistant to French, gives the user a name and adds two projects first.
Run the script against a host that was just started: the host keeps its tasks and its projects.

| File | What it shows |
| --- | --- |
| [orb.png](orb.png) | The orb at rest |
| [task-fan.png](task-fan.png) | Task fan: a session that waits for a permission, in a folder with no project |
| [projects-all.png](projects-all.png) | Projects view, "All projects": the cards, the folder with no project, "To handle" on the right |
| [projects-subject.png](projects-subject.png) | Projects view: a project, its subject, the band of tasks, the thread of a task |
| [projects-attention.png](projects-attention.png) | Projects view, "To handle" |
| [projects-attention-decision.png](projects-attention-decision.png) | Projects view, "To handle": a request for agreement with "Allow" and "Refuse" on its card |
| [projects-offer.png](projects-offer.png) | Projects view, "General": the offer in a few words in the panel, and its card in the thread of the subject |
| [projects-view-settings.png](projects-view-settings.png) | "Projects view" page of the settings: the thresholds of the offer |
| [projects-task-log.png](projects-task-log.png) | Projects view: the thread of a task Jarvis started, its files written and its full log |
| [projects-thread.png](projects-thread.png) | Projects view: the thread of the project, with what moves in its subjects and a message to the agent of the project |
| [projects-page.png](projects-page.png) | "Projects" page of the settings |
| [phone.png](phone.png) | The phone in a browser (`/mobile`, ADR 0028): orb of the PC, a typed text and its answer |
| [phones-settings.png](phones-settings.png) | "Phones" page of the settings: the server open, the QR code and the one-time code of the pairing |
| [phone-pairing.png](phone-pairing.png) | The pairing screen of the phone in a browser (`/mobile?paired=false`): scan greyed in the web version |
| [phone-journal.png](phone-journal.png) | The diagnostic log of the phone in a browser: the state of the link, the PC, and what the phone noted, newest first |
