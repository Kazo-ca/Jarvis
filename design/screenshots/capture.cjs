// Takes the screenshots of this folder from the Web host (simulated services, no model, no microphone).
// 1. dotnet run --project src/Kazo.Jarvis.Web
// 2. node design/screenshots/capture.cjs http://localhost:5180
// The host keeps its state: run it against a host that was just started.
const { chromium } = require('playwright');
const path = require('node:path');

const base = process.argv[2] ?? 'http://localhost:5180';
const shot = name => path.join(__dirname, name + '.png');
const press = (page, id) => page.locator(id).dispatchEvent('click');

(async () => {
const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 1600, height: 1000 }, deviceScaleFactor: 2 });
await page.goto(base);
await page.locator('#jarvis-root[data-interactive="true"]').waitFor();
const orb = page.locator('.orb-frame .orb');
const view = page.locator("[data-dialog-key='Projects.View']");
const settings = page.locator("[data-dialog-key='Settings.Window']");

// The orb at rest.
await page.locator('.orb-frame').screenshot({ path: shot('orb') });

// The pictures are taken in French, with the name of the user and a few projects that have no session yet.
await press(page, '#open-settings');
await settings.locator("[data-settings-page='Settings.Language']").click();
await settings.locator("[data-language='fr']").check();
await settings.locator("[data-settings-page='Projects.View']").click();
await settings.locator('[data-view-user-name]').fill('Benoit');
await settings.locator('[data-view-user-name]').blur();
await settings.locator("[data-settings-page='Projects.Catalog']").click();
for (const [name, folder] of [['Kazo.Jarvis', '/home/demo/projets/kazo-jarvis'], ['Domotique', '/home/demo/projets/domotique']]) {
  await settings.locator('[data-project-add-name]').fill(name);
  await settings.locator('[data-project-add-folder]').fill(folder);
  await settings.locator('[data-project-add]').click();
  await settings.locator('[data-project]').filter({ hasText: name }).first().waitFor();
}
await settings.locator("[data-settings-page='Settings.Language']").click();
await settings.locator('.dialog-close').click();

// Four sessions started by hand ended in the same folder: the subject takes a lot of room in « Général ».
for (let ended = 0; ended < 4; ended++) {
  await press(page, '#hand-session-work');
  await press(page, '#hand-session-end');
}

// A fifth one works in that folder, starts a sub-agent and waits for a permission.
await press(page, '#hand-session-work');
await press(page, '#hand-session-subtask');
await press(page, '#hand-session-wait');

// The task fan (right click on the orb). The buttons of the test bench are hidden for the picture.
await page.addStyleTag({ content: '.host-controls { visibility: hidden; }' });
await orb.click({ button: 'right' });
await page.locator('[data-fan][data-fan-phase="Open"]').waitFor();
await page.waitForTimeout(600);
await page.screenshot({ path: shot('task-fan') });
await page.locator('[data-fan]').press('Escape');
await page.locator('[data-fan]').waitFor({ state: 'detached' });

// The projects view (double click on the orb): all the projects, with the folder that has no project yet.
await orb.dblclick();
await view.locator('[data-projects-all]').waitFor();
await view.screenshot({ path: shot('projects-all') });

// « Général » offers to make a project of the subject (ADR 0026, section 6): a few words in the panel, and the
// card that creates it in the thread of the subject (mock-up 4).
await view.locator("[data-rail='_general']").click();
await view.locator('[data-offer-open]').click();
await view.locator('[data-thread] [data-offer]').waitFor();
await view.screenshot({ path: shot('projects-offer') });
await view.locator("[data-rail='_all']").click();

// The folder gets its project; the view shows the project, its subject, the band of tasks and the task thread.
await view.locator('[data-folder-card]').click();
const request = settings.locator('[data-project-request]');
await request.locator('[data-project-request-name]').fill('Kazo Bar');
await request.locator('[data-project-request-create]').click();
await request.waitFor({ state: 'detached' });
await settings.screenshot({ path: shot('projects-page') });
// The thresholds of the offer have their own page, right after « Projets ».
await settings.locator("[data-settings-page='Projects.View']").click();
await settings.locator('[data-offer-tasks]').waitFor();
await settings.screenshot({ path: shot('projects-view-settings') });
await settings.locator("[data-settings-page='Projects.Catalog']").click();
// Claude Code may work in the folder of the project: needed further down for a session Jarvis starts itself.
const entry = settings.locator("[data-project='kazo-bar']");
await entry.locator('[data-project-allow]').click();
await entry.locator('[data-project-allow-confirm]').click();
await settings.locator("[data-project='kazo-bar'][data-project-allowed='true']").waitFor();
await settings.locator('.dialog-close').click();
await view.locator("[data-rail='kazo-bar']").click();
// A message written in the thread of the subject: the agent of the project answers. Jarvis takes a text only
// at rest, and the ends of the sessions are announced first.
await page.locator('#jarvis-root[data-phase="Idle"]').waitFor({ timeout: 60000 });
await view.locator('[data-thread-text]').fill('où en est le pied de page ?');
await view.locator('[data-thread-send]').click();
await view.locator("[data-thread-message='answer'][data-thread-pending='false']").waitFor();
await view.locator('[data-step][data-step-kind="Active"]').first().click();
await view.locator('[data-task-thread]').waitFor();
await view.screenshot({ path: shot('projects-subject') });

// What waits for the user, all projects together.
await view.locator("[data-rail='_attention']").click();
await view.locator('[data-attention]').waitFor();
await view.screenshot({ path: shot('projects-attention') });

// A work handed to Claude Code from the thread of the subject: the thread of its task lists the file written
// and unfolds its full log (ADR 0026, section 5).
await view.locator("[data-rail='kazo-bar']").click();
await page.locator('#jarvis-root[data-phase="Idle"]').waitFor({ timeout: 60000 });
await view.locator('[data-thread-text]').fill('Demande à Claude Code d\'écrire les notes');
await view.locator('[data-thread-send]').click();
// Its request to write waits in « À traiter », with its buttons on its card (mock-up 2).
const confirmation = page.locator("[data-dialog-key='Permissions.Confirmation']");
await confirmation.waitFor({ timeout: 60000 });
await view.locator("[data-rail='_attention']").click();
const asking = view.locator("[data-attention-decides='true']");
await asking.waitFor();
// On Windows the confirmation is a window of its own; the Web host draws it over the view: hidden for the picture.
const layer = confirmation;
await layer.evaluate(element => element.style.visibility = 'hidden');
await view.screenshot({ path: shot('projects-attention-decision') });
await layer.evaluate(element => element.style.visibility = '');
await asking.locator('[data-attention-allow]').click();
await confirmation.waitFor({ state: 'detached' });
await view.locator("[data-rail='kazo-bar']").click();
const written = view.locator('[data-step][data-step-kind="Done"]').filter({ hasText: 'notes' });
await written.click({ timeout: 60000 });
await view.locator('[data-task-log-toggle]').click();
await view.locator("[data-task-log] [data-log-kind='Ended']").waitFor();
await page.locator('#jarvis-root[data-phase="Idle"]').waitFor({ timeout: 60000 });
await view.screenshot({ path: shot('projects-task-log') });

// The thread of the project (ADR 0026, section 2): what moves in its subjects, and a conversation of its own.
await view.locator('[data-project-thread-open]').click();
await view.locator("[data-subject-thread='_project']").waitFor();
await view.locator('[data-thread-text]').fill('où en est le projet ?');
await view.locator('[data-thread-send]').click();
await view.locator("[data-thread-message='answer'][data-thread-pending='false']").last().waitFor();
await page.locator('#jarvis-root[data-phase="Idle"]').waitFor({ timeout: 60000 });
await view.screenshot({ path: shot('projects-thread') });

// The phone (ADR 0028): the /mobile page in a phone-sized window, linked to this host, after a typed text.
const phone = await browser.newPage({ viewport: { width: 412, height: 915 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true });
await phone.goto(base + '/mobile');
await phone.locator('[data-phone-home][data-link-status="Connected"]').waitFor({ timeout: 30000 });
await page.locator('#jarvis-root[data-phase="Idle"]').waitFor({ timeout: 60000 });
await phone.locator('[data-phone-text]').fill('Good evening, Jarvis.');
await phone.locator('[data-phone-send]').click();
await phone.locator('[data-phone-answer]').last().waitFor({ timeout: 60000 });
await phone.waitForTimeout(500);
await phone.screenshot({ path: shot('phone') });

// The journal of the phone (stage4/x-diagnostics): from the settings, what the phone noted about the link.
await phone.locator('[data-phone-settings-open]').click();
await phone.locator('[data-phone-settings] [data-phone-journal-open]').click();
await phone.locator('[data-phone-journal-line]').first().waitFor();
await phone.waitForTimeout(500);
await phone.screenshot({ path: shot('phone-journal') });

// Pairing (stage4/2-pairing): the « Phones » page with the code QR, and the pairing screen of the phone. The
// buttons of the test bench are hidden since the task fan: the button is pressed without being seen.
await press(page, '#open-settings');
await settings.locator("[data-settings-page='Mobile.Phones']").click();
await settings.locator('[data-phones-open]').check();
await settings.locator('[data-phones-server][data-phones-listening="true"]').waitFor();
await settings.locator('[data-phones-pair]').click();
await settings.locator('[data-phones-qr] svg').waitFor();
await settings.screenshot({ path: shot('phones-settings') });
const pairing = await browser.newPage({ viewport: { width: 412, height: 915 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true });
await pairing.goto(base + '/mobile?paired=false');
await pairing.locator('[data-phone-pairing]').waitFor({ timeout: 30000 });
await pairing.locator('[data-pairing-address]').fill('192.168.1.20');
await pairing.screenshot({ path: shot('phone-pairing') });

await browser.close();
})();
