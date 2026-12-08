# Vue des projets

Chantier `stage2/24-projects-view`. Décision : [ADR 0026](adr/0026-projects-subjects-and-their-threads.md),
sections 3, 5, 7 et 8 ; [ADR 0027](adr/0027-orb-gestures.md) pour le double-clic. Ce premier chantier **lit**
le tableau des tâches et le catalogue des projets. Le chantier `stage2/26-subject-thread-writing` y ajoute
l'écriture dans le fil d'un sujet (section 4).

![Un projet, son sujet, la bande des tâches et le fil d'une tâche](../../../design/screenshots/projects-subject.png)

## Ce que voit l'utilisateur

- **Un double-clic sur l'orbe** ouvre la vue, en plein écran sur Windows. Elle rouvre là où l'utilisateur
  l'a laissée, tant que Jarvis tourne.
- **Le rail**, à gauche : ◆ « À traiter » avec le nombre de tâches qui attendent, ▦ « Tous les projets », une
  entrée par projet (deux lettres et son nombre en attente), 💬 « Général », et « + » qui ouvre la page
  « Projets » des réglages.
- **« À traiter »** liste les tâches qui attendent l'utilisateur, tous projets confondus, la plus ancienne
  d'abord. Un clic ouvre le projet, le sujet et le fil de la tâche.
- **« Tous les projets »** montre une carte par projet : ce qui attend, jusqu'à trois tâches en cours avec
  l'avancement de leurs sous-tâches, le dernier mot. Un dossier où une session travaille sans projet a sa carte,
  qui ouvre la page « Projets ».
- **Le panneau du projet** : son dossier, le fil du projet (le dernier mot de ses sujets), les sujets actifs
  avec leur barre faites / en cours / prévues, puis les sujets terminés depuis sept jours.
- **Au centre**, le sujet : le chemin Projet › Sujet, la bande des tâches numérotées `T1`, `T2`… (✓ faite,
  ● en cours, ○ prévue, ✕ arrêtée ; ambre quand elle attend), les sous-tâches des tâches en cours sur une
  ligne, puis le fil du sujet. « Tout voir » déplie la bande au-delà de six tâches ; une tâche en cours reste
  toujours visible.
- **À droite**, le fil de la tâche ouverte (statut, qui travaille, durée, résumé, sous-tâches en lecture
  seule, messages, fichiers écrits, journal complet sur demande, dossier) ; sinon « Retrouver », qui cherche dans les titres et les résumés des tâches du projet.

## D'où viennent les projets, les sujets et les tâches

`ProjectsOverview.From(tâches, catalogue)` est une fonction pure, sans horloge ni stockage.

| Niveau | Règle |
| --- | --- |
| Projet | Celui du catalogue qui tient le dossier de la tâche (`IProjectCatalog.OwnerOf`). Tous les projets du catalogue sont montrés, même sans tâche |
| Général | Projet intégré, toujours dernier : toute tâche dont le dossier n'appartient à aucun projet |
| Sujet | Dans un projet : le sujet de la tâche (`WorkTask.Topic`, donc la branche). Dans Général : la clé de projet de la tâche (le dépôt ou le nom du dossier), sinon son sujet |
| Tâche | Une tâche du tableau sans tâche parente, numérotée dans l'ordre de création dans son sujet |
| Sous-tâche | Une tâche dont la tâche parente existe ; jamais une tâche du sujet |

`Pending` est « prévue », `Done` « faite », `Abandoned` « arrêtée », tout le reste « en cours ». Un sujet est
terminé quand toutes ses tâches sont faites ou arrêtées.

**Le fil du sujet** mêle, du plus ancien au plus récent, des lignes calculées (une au début de chaque tâche,
une à sa fin avec son résumé, une quand elle attend l'utilisateur) et les messages écrits dans le fil.

## Écrire dans le fil d'un sujet

Chantier `stage2/26-subject-thread-writing` (ADR 0026, section 4).

- Sous le fil, une ligne de saisie. Le message part comme une demande tapée ordinaire
  (`TextSubmitted`), avec l'adresse du fil : `ThreadAddress(Projet, Sujet, Tâche, Étiquette, Titre)`.
- **`T3> oui, on fait comme ça`** répond à la tâche `T3` du sujet (`SubjectAnswer.Parse`) : le préfixe est
  retiré, le message porte l'étiquette `T3` dans le fil et apparaît aussi dans le fil de la tâche. Une tâche
  que le sujet n'a pas est refusée et le texte reste dans la saisie.
- **Qui répond.** Dans un projet du catalogue, l'agent « Projet » reçoit la demande directement, sans passage
  de main, avec le dossier et la mémoire du projet, et une ligne qui dit le sujet (et la tâche, avec son titre).
  Dans Général, l'agent Jarvis répond comme dans la fenêtre de conversation, avec la même ligne.
- **Où c'est gardé.** Le tour va au journal de la conversation avec son adresse (`ConversationTurn.Thread`).
  `ISubjectThreads` (noyau), tenu par la tranche `Conversation/Dialogue`, rend les tours d'un fil ; la vue ne
  référence pas la conversation. Le même tour se voit donc aussi dans la fenêtre de conversation.
- **Pendant que Jarvis écoute, réfléchit ou parle** (décision de Benoit du 30 novembre 2026), le message est
  **gardé** : il s'affiche à la fin du fil, estompé, avec « en attente : envoyé dès que Jarvis a fini » et
  « Retirer ». `KeptMessages` (singleton de la tranche) envoie le plus ancien chaque fois que Jarvis revient
  au repos, dans l'ordre d'écriture ; un message ne quitte la liste que quand son tour a commencé, donc une
  annonce qui prend le repos avant lui ne le perd pas. Au plus 20 messages attendent. La liste vit en
  mémoire : un message encore en attente quand Jarvis se ferme est perdu.

## Parler dans un fil et choisir l'agent

Chantier `stage2/32-speak-in-thread` (ADR 0026, sections 4 et 7 ; demande de Benoit du 30 novembre 2026).

- **« Parler ».** À côté de « Envoyer », un bouton lance l'écoute pour ce fil : `ActivationRequested` porte
  l'adresse du fil (`Thread`), la machine à états la met sur `TurnStarted`, et la conversation range le tour
  parlé dans ce fil, avec sa réponse. Dire « Hey Jarvis » ou cliquer l'orbe reste un tour sans fil.
- **« Pour la tâche 3, … »** dit dans un fil vaut `T3>` écrit (`SpokenTask.Parse`, tranche
  `Conversation/Dialogue`) : « pour la tâche 3 », « à la tâche trois », "for task 3", "to task three" ; le
  numéro en chiffres ou en lettres de un à dix. Le préfixe est retiré, le message porte l'étiquette `T3`. La
  conversation demande la tâche à `ISubjectTasks` (noyau), tenu par la vue (`SubjectTasks`) : mêmes numéros
  que la bande. Une tâche que le sujet n'a pas : la phrase entière va au sujet.
- **Choisir l'agent.** Une liste devant la saisie : « Agent du fil » (défaut) ou un agent du catalogue.
  L'identité va dans l'adresse (`ThreadAddress.Agent`) ; l'agent choisi répond à la place de l'agent du
  projet ou de Jarvis, pour ce qui est écrit comme pour ce qui est dit. Un agent qui n'existe plus ne change
  rien. Le nom de l'agent qui a répondu est montré devant la réponse.

## Le fil du projet

Chantier `stage2/33-project-thread-and-archives` (ADR 0026, section 2 ; demande de Benoit du 30 novembre 2026).

![Le fil d'un projet](../../../design/screenshots/projects-thread.png)

- « Ouvrir », dans le bloc « Fil du projet » du panneau, met le fil du projet au centre, à la place du fil
  d'un sujet. Il n'a pas de bande de tâches.
- **Ce qu'on y voit.** Le début, l'attente et la fin de chaque tâche de **tous** les sujets du projet, chaque
  ligne précédée du nom de son sujet : un clic sur ce nom ouvre le sujet, un clic sur `T3` ouvre la tâche dans
  son sujet. Et ce qui a été écrit ou dit au projet, avec les réponses.
- **Une conversation à lui.** La saisie, « Parler » et le choix de l'agent sont les mêmes que dans un sujet.
  L'adresse est `ThreadAddress(Projet, "_project")` (`ThreadAddress.ProjectThread`, noyau). L'agent « Projet »
  répond (Jarvis dans Général), avec le dossier et la mémoire du projet et une ligne qui dit qu'on est dans le
  fil du projet. Un message écrit là ne se voit pas dans le fil d'un sujet.
- Un travail remis à Claude Code depuis ce fil n'appartient à aucun sujet fait à la main : il prend le sujet
  de sa branche, comme une session lancée ailleurs.
- `T3>` et « pour la tâche 3 » ne valent rien ici : le fil du projet n'a pas de tâches à lui.

## Renommer, archiver, supprimer un sujet

Même chantier (ADR 0026, section 11). Sous le titre d'un sujet :

- **Renommer.** Tout sujet qui a un nom (pas « Sans sujet »). Le nom donné est gardé dans les réglages
  (`ProjectsViewOptions.Marks`, un `SubjectMark` par sujet changé) ; la clé du sujet, sa branche et ses tâches
  ne changent pas. Un nom vide lui rend son propre nom.
- **Archiver.** Un sujet sans tâche en cours. Il quitte les sujets actifs et terminés et se retrouve sous
  « Archives · N », repliées en bas du panneau ; « Restaurer » l'en sort. Un sujet archivé dont une tâche
  repart revient de lui-même dans les sujets actifs.
- **Les archives montrent aussi** les sujets terminés depuis plus de 7 jours, qui n'étaient plus montrés
  nulle part.
- **Supprimer.** Seulement un sujet fait à la main qui n'a aucune tâche, après un second clic. Ce qui a été
  écrit dans son fil reste dans la conversation, mais n'est plus montré dans la vue.

## Répondre à la session d'une tâche (`T3>`)

Chantier `stage2/27-answer-task-session` (ADR 0026, section 4 ; réponses de Benoit du 23 novembre 2026).
Quand le message répond à une tâche (`T3> …`), la conversation demande d'abord à
`IClaudeTasks.ContinueAsync(tâche, message, langue)` :

| La tâche | Ce qui se passe | Ce que dit Jarvis dans le fil |
| --- | --- | --- |
| Session lancée par Jarvis, terminée (faite ou bloquée) | La session est **reprise** avec le message (`claude --resume <session>`), dans le même dossier, avec le budget et le plafond habituels. La même tâche repasse « en cours » (`TaskChange.Reopen`), puis finit comme une autre | « Je transmets votre réponse à la session Claude Code de … » |
| Session lancée par Jarvis, encore en cours | La réponse est **gardée** (au plus 10 par session) : en mode sans écran une session ne lit pas de message avant d'avoir fini. Quand son travail est **fait**, elle est reprise avec les réponses gardées, dans l'ordre, séparées par une ligne vide. Arrêtée ou bloquée, elle n'est pas relancée : le journal de la tâche dit que les réponses n'ont pas été remises | « La session … travaille encore. Je garde votre réponse et je la lui remets dès qu'elle a fini. » |
| Session lancée à la main (crochets) | Rien : ce n'est pas une session de Jarvis | Il ne peut pas lui écrire ; le message reste dans le fil |
| Session inconnue, dossier plus autorisé, trop de sessions, plafond atteint, Claude Code introuvable | Rien | La cause |
| Autre tâche (pas une session Claude Code) | — | L'agent local répond, comme pour un message au sujet |

Dans les quatre premiers cas aucun modèle n'est appelé : la phrase est fixe, le tour est gardé avec son
adresse et une entrée de passage de main vers « Claude Code » (échec `NotContinued` quand rien n'est repris
ni gardé ; `ClaudeTaskOpening.Kept` dit qu'une réponse est gardée).
Le message part **mot pour mot**, sans résumé ni rappel de la mémoire du projet : la session a déjà son
contexte. La fin de la session reprise est annoncée comme celle d'une session neuve.

Écart : le tableau des tâches ne ramenait jamais une tâche terminée (ADR 0013). `TaskChange.Reopen` le permet,
demandé seulement par `ClaudeTaskRunner` une fois la session relancée ; un crochet tardif n'y arrive toujours
pas. Une reprise qui ne démarre pas laisse la tâche telle qu'elle a fini.

## Proposer de faire un projet d'un sujet de Général

Chantier `stage2/28-general-project-offer` (ADR 0026, sections 6 et 11, point 3).

- Dans le panneau de « Général », une carte par sujet qui a pris **4 tâches ou 30 messages en 7 jours**
  (`ProjectOffer.For`, fonction pure). Elle propose un nom (celui du sujet, modifiable) et un dossier (celui
  où travaillent le plus de ses tâches) et dit que le sujet, ses tâches et leurs fils sont déplacés.
- **Créer** appelle `IProjectCatalog.CreateAsync(nom, dossier)` et ouvre le nouveau projet. **Changer le
  dossier** ouvre la page « Projets ». **Plus tard** cache la proposition 7 jours. **Refuser** ne la repropose
  plus pour ce sujet. Jarvis ne crée jamais un projet seul.
- Un sujet dont aucune tâche n'a de dossier n'est pas proposé : il n'y a pas où faire le projet.
- Les seuils et les réponses sont dans la section de réglages `Projects.View` (`ProjectsViewOptions` :
  `OfferTasks`, `OfferMessages`, `OfferDays`, `LaterDays`, `Refused`, `Later`).
- Ils se règlent dans la page **« Vue des projets »** des réglages (`ProjectsViewPage`, juste après
  « Projets » ; décision de Benoit du 30 novembre 2026) : tâches (1 à 1000), messages (1 à 10000), jours
  comptés et jours de « Plus tard » (1 à 365). Une valeur hors limites ne change rien et la page le dit. La
  page liste aussi les propositions refusées ; « Proposer de nouveau » en oublie une.

**Ce qui est « déplacé ».** Les tâches suivent d'elles-mêmes : une tâche appartient au projet qui tient son
dossier. Les messages gardent l'adresse où ils ont été écrits ; `ThreadHomes.HomeOf` dit où les montrer :

1. une réponse à une tâche (`T3>`) est montrée dans le sujet où se trouve cette tâche ;
2. un message au sujet reste là où il a été écrit tant que ce sujet existe ;
3. quand les tâches d'un sujet de Général sont parties dans un projet, le message va avec la tâche qui était
   la plus récente au moment où il a été écrit (la plus ancienne s'il les précède toutes).

Noyau : `IProjectCatalog.CreateAsync`, `ISubjectThreads.All`.

## « + Nouveau sujet »

Chantier `stage2/29-new-subject` (ADR 0026, section 11, point 2).

- Sous les sujets actifs d'un projet (et de « Général »), « + Nouveau sujet » demande un nom. Le sujet existe
  aussitôt, sans tâche, avec son fil : on y écrit et l'agent du projet répond.
- Il est gardé dans les réglages `Projects.View` (`UserSubject` : projet, clé `subject:<nom>`, nom, date). La
  clé vient du nom, sans accents, et reste unique dans le projet.
- **Ses tâches.** Un travail remis à Claude Code depuis le fil d'un sujet d'un projet devient une tâche de ce
  sujet : `ClaudeTaskRequest.Topic` porte la clé du sujet, et la tâche est créée avec ce sujet. Cela vaut pour
  tout sujet d'un projet, pas seulement ceux faits à la main. Dans « Général », le sujet d'une session reste
  son dossier.
- Un sujet fait à la main reste ouvert tant qu'il n'a pas de tâche ; ensuite il se termine comme les autres,
  quand toutes ses tâches sont faites ou arrêtées.

## Les fichiers et le journal d'une tâche

ADR 0026, section 5. Le fil d'une tâche montre **les fichiers qu'elle a écrits** et, sur demande, son
**journal complet**.

- Le journal est tenu par qui fait le travail. Aujourd'hui : `ClaudeTaskRunner`, pour les sessions Claude Code
  **lancées par Jarvis**. Il note le démarrage (et chaque reprise), chaque outil utilisé avec ce sur quoi il
  porte (`Write C:\src\bar\NOTES.md`, `Bash dotnet test`), chaque fichier une fois écrit, un outil qui échoue
  ou qui est refusé, ce que la session dit à la fin d'un tour, et la fin.
- Un fichier n'est listé qu'après une écriture **réussie** (`Write`, `Edit`, `MultiEdit`, `NotebookEdit`) : une
  écriture refusée n'écrit rien. Les fichiers créés par une commande `Bash` ne sont pas connus.
- Le journal ne garde **jamais le contenu** écrit ni le résultat d'un outil : seulement l'outil et sa cible.
  Une ligne fait au plus 500 caractères, sur une seule ligne ; un texte qui ressemble à un secret
  (`SecretShapes`) est remplacé par `[…]`. Un journal s'arrête à 500 lignes.
- Il vit dans la collection `Tasks.Log` de `jarvis.db`, sur cet ordinateur seulement, et il est effacé quand
  sa tâche quitte le tableau.
- Une session lancée **à la main** n'a pas de journal : ses hooks disent son état, pas ses outils. Le fil de
  la tâche le dit.
- À l'écran : « Fichiers écrits » (chaque fichier une fois, chemin depuis le dossier de la tâche), puis
  « Journal complet (N) » qui déplie les lignes avec leur heure, et « Replier ».

| Élément | Où | Rôle |
| --- | --- | --- |
| `ITaskLog`, `TaskLogEntry`, `TaskLogKind` | noyau, `Tasks/` | Le contrat : ajouter une ligne, lire le journal d'une tâche |
| `TaskLog` | tranche `Tasks/Journal` | Le journal dans `jarvis.db` : limites, masque, effacement |
| `ToolNote` | tranche `ClaudeCode/Launch` | Ce qu'on garde d'un outil : son nom, sa cible, le fichier écrit |

Le dossier de la tranche s'appelle `Journal` et non `Log` : `.gitignore` écarte tout dossier `log/`.

## Habillage

L'allure de la vue suit les maquettes de l'ADR 0026 ([ADR 0031](adr/0031-projects-window-and-orb-slot.md),
section 4) : fond bleu nuit avec une trame, panneaux à coins marqués, étiquettes en petites capitales
espacées, étiquettes de tâche pleines et colorées par état (vert faite, cyan en cours, ambre en attente).
Tout est dans `ProjectsView.razor.css` ; les coins des panneaux sont des couches de fond, sans élément ajouté.
Fait au chantier 35 : l'habillage commun. Restent les éléments manquants du
panneau, du centre, de la colonne de droite et de « Tous les projets » (38 à 40).

## La fenêtre et sa barre d'état

Chantier 36 (ADR 0031, sections 1 et 2). La vue demande une fenêtre « sans cadre du système »
(`DialogRequest.OwnFrame`) et dessine sa barre, `ProjectsStatusBar` : « J.A.R.V.I.S », l'état de l'assistant
dans la couleur de l'orbe, le modèle du premier fournisseur, le nombre de projets, le nombre de sessions
Claude Code, la dépense cloud sur son plafond (ambre à 80 %), la date et l'heure, les réglages, puis réduire,
agrandir / restaurer et fermer. Appuyer sur la barre déplace la fenêtre, un double-clic l'agrandit ou la
restaure. Les commandes passent par le contrat du noyau `IWindowFrame` ; la fermeture par `IDialogService`.

- **Windows :** `DialogWindow` garde le cadre du système (la fenêtre s'agrandit sur la zone de travail, donc
  la barre des tâches reste visible, et elle s'ancre) et `WindowChrome` retire ce que le système en dessine.
  Une marge de 4 pixels autour de la page sert à redimensionner ; agrandie, la marge disparaît. Le
  déplacement confie l'appui au système (`WM_NCLBUTTONDOWN` sur la barre de titre).
- **Web de test :** `OverlayDialogService` joue le cadre : une vue réduite est cachée et revient quand on la
  redemande, une vue restaurée est plus petite, rien ne se déplace.

Choix provisoires : le mot d'éveil n'est pas dans la barre (son réglage appartient à une autre tranche, il
faudrait un contrat du noyau) ; les sessions sont recomptées toutes les 30 secondes, avec l'heure ; le modèle
montré est celui du premier fournisseur de la liste.

## L'orbe dans la vue

Chantier 37 (ADR 0031, section 3). L'en-tête du panneau du projet (en haut à droite), ou le bandeau de
« Tous les projets » et de « À traiter », a un emplacement pour l'orbe. L'ADR 0031 le plaçait dans l'en-tête du
panneau central ; le mainteneur l'a déplacé dans le panneau du projet le 1er décembre 2026, sur la capture du
chantier 37. Tant que la fenêtre de la vue est ouverte et non réduite, la vue
« retient » l'orbe (`IOrbDock.Hold`, noyau) : l'hôte cache son orbe flottante sans toucher au réglage
« affichée ou cachée », et la vue dessine le composant que la tranche de l'orbe déclare (`OrbFace`, un
`Type` ; la vue ne référence pas cette tranche). Réduite ou fermée, la vue rend l'orbe.

Un double-clic sur l'orbe de la vue ferme la vue : `ProjectsViewOpener` ferme la fenêtre quand elle est déjà
à l'écran et que l'hôte sait retenir l'orbe ; réduite, il la ramène.

Choix provisoires : l'orbe de la vue fait 7 rem (112 px) de côté, plus petite que l'orbe flottante ; si une
autre application passe devant la vue, l'orbe flottante ne revient pas.

## Le panneau du projet et le centre

Chantier 38, d'après la maquette 3.

- **Panneau du projet.** La pastille dit « Agent : » et le nom du projet. La carte du fil du projet porte une
  puce « Projet », l'heure du dernier mouvement et sa phrase entre guillemets, avec qui l'a dite. Chaque sujet
  a un point de couleur (ambre s'il attend, cyan s'il travaille, vert s'il est terminé). « + Nouveau sujet » et
  « Archives » sont au pied du panneau, qui reste en bas.
- **Centre.** Sous le titre, une ligne dit « Sujet · Fil du sujet · Démarré » et l'heure (le jour aussi si ce
  n'est pas aujourd'hui). « Tout voir » est à droite du titre des tâches. Dans le fil, une ligne centrée dit le
  jour quand il change, et l'heure après plus d'une heure de silence. Les messages de l'utilisateur portent son
  nom : celui de la page « Vue des projets » (`ProjectsViewOptions.UserName`), sinon celui de la session
  Windows. La saisie est un seul champ : le micro (« Parler ») à gauche, l'agent qui répond et « Envoyer » à
  droite.

Le dépôt, la branche (chantier 44) et la PR d'un sujet (chantier 47, ADR 0033) sont décrits dans
« Finitions de la vue ».

Choix provisoires : le nom vide prend celui de la session Windows ; une heure de silence fait une ligne
d'heure ; la pastille de l'agent porte le nom du projet, parce qu'un seul agent « Projet » sert tous les
projets (ADR 0025).

## La colonne de droite

Chantier 39, d'après la maquette 3.

- **Fil d'une tâche.** Un en-tête (« Fil de la tâche », « × Fermer », le titre, l'état coloré), puis une carte
  par partie : résumé, sous-tâches, fichiers (avec leur nombre), messages de la tâche, journal, dossier. Le
  pied reste en bas de la colonne : « Journal complet » et « ↩ Retour au sujet ».
- **Retrouver.** Quand aucune tâche n'est ouverte : le champ, quatre filtres (Tout, En cours, En attente,
  Terminées), puis les résultats rangés par jour, chacun avec son point de couleur et son heure. Ctrl+K y
  mène depuis toute la vue, et referme d'abord le fil d'une tâche.

Choix provisoires : la maquette 4 ne montre pas de colonne de droite quand aucune tâche n'est ouverte ; on
garde « Retrouver » à cet endroit, parce que la recherche n'a pas d'autre place. Ctrl+K est écouté par la vue
elle-même, pas par Windows : il faut que la vue ait le focus.

## Tous les projets et À traiter

Chantier 40, d'après la maquette 2.

- **Tous les projets.** Chaque carte porte le pictogramme du projet (ses deux lettres), son nom, son dossier,
  des pastilles (ce qui attend en ambre, ce qui est en cours, ce qui est terminé), les tâches en cours avec un
  carré par sous-tâche, puis « Fil » avec l'heure et la dernière phrase. Un tri par activité ou par nom ;
  « Général » reste le dernier. La carte d'un dossier sans projet a les boutons « Assigner à un projet » et
  « Créer un projet » ; une carte en pointillé fait un « Nouveau projet ». Les trois mènent à la page
  « Projets ».
- **À traiter.** La colonne de droite de « Tous les projets », et la page du rail : une carte par tâche qui
  attend, avec son état, depuis quand, son projet et son sujet, et « Voir » qui ouvre son fil.
- **Proposition de Général.** La carte du panneau porte l'en-tête « Jarvis propose ».
- **Jours.** Les jours (barre d'état, fil, Retrouver) sont écrits dans la langue de l'assistant.
- **Captures.** `design/screenshots/capture.cjs` passe en français, donne un nom à l'utilisateur et ajoute
  deux projets avant de prendre les images.

Pas fait : les erreurs dans « À traiter », la vue ne connaît que ce qui attend. La suite est dans
« Finitions de la vue ».

## Finitions de la vue

Chantiers 41 à 44, ce qui restait après le chantier 40.

- **Le fil suit ce qui s'écrit** (chantier 41). Le fil d'un sujet s'ouvre sur sa dernière ligne. Une ligne
  nouvelle le fait descendre tant que l'utilisateur est en bas ; s'il est remonté lire plus haut, le fil ne
  bouge pas et un bouton « Nouvelles lignes » apparaît au pied du fil, qui ramène en bas. Un petit script
  (`ProjectsView.razor.js`) observe la liste : pas de minuterie, rien à chaque image.
- **Autoriser et Refuser dans « À traiter »** (chantier 42). La demande d'accord ouverte (ADR 0023) a ses
  boutons sur la carte de la tâche qui la pose, avec la phrase de la demande, et cette carte passe en tête.
  Un clic là est un clic sur le PC, le même canal que la fenêtre de confirmation et l'éventail. La tâche qui
  pose la demande compte dans « À traiter » et dans le badge du rail même si son état ne dit pas encore
  qu'elle attend ; une demande qu'aucune tâche ne pose (un outil de la conversation) a sa propre carte.
- **La proposition dans le fil du sujet** (chantier 43, maquette 4). Le panneau de « Général » la dit en
  quelques mots (« Vous travaillez beaucoup sur … En faire un projet ? ») avec « Créer le projet », « Plus
  tard » et « Non ». « Créer le projet » ouvre le sujet : au bas de son fil, une ligne `*` de Jarvis dit
  pourquoi, puis la grande carte « Créer un projet à partir de ce sujet » porte le nom, le dossier, ce qui
  sera déplacé, et « Créer le projet », « Changer le dossier », « Plus tard ».
- **Dépôt et branche** (chantier 44, maquette 3). Le tableau des tâches connaît déjà le dépôt (le `origin`
  du dossier d'une session, lu dans `.git` sans lancer Git) et la branche de chaque tâche. Le panneau montre
  à côté du dossier le dépôt où travaillent la plupart des tâches du projet (`propriétaire/nom` sur GitHub).
  Le centre dit « Branche » et son nom sous le titre du sujet. Dans le panneau, un sujet porte sa branche à
  droite quand son nom ne la dit pas déjà (sujet renommé, sujet de « Général »).
- **La PR d'un sujet** (chantier 47, [ADR 0033](adr/0033-subject-pull-request-through-gh.md)). Contrat du
  noyau `IPullRequests` ; l'hôte Windows lance `gh pr list --repo <propriétaire>/<nom> --head <branche> --state
  all` (adaptateur `GhPullRequests`, réponse gardée 5 minutes, 10 secondes au plus) avec la connexion de
  l'utilisateur, sans jeton gardé par Jarvis ; l'hôte Web a `SimulatedPullRequests` et le bouton
  `#hand-session-branch`. Seuls les dépôts de `github.com` sont demandés, une fois par dépôt et branche tant
  que la vue est ouverte. Le panneau montre « PR 62 » à droite du sujet (à la place de la branche) ; le centre,
  « PR 62 · ouverte » à côté de la branche, avec le titre de la PR en infobulle. Sans `gh`, rien n'est montré.
- **Captures** (chantier 45). `capture.cjs` montre la proposition dans le fil et prend
  `projects-attention-decision.png` (la demande d'accord sur sa carte, la fenêtre de confirmation cachée pour
  l'image). La carte d'« À traiter » n'est plus un bouton (elle porte des boutons) : sa largeur compte son
  rembourrage (`box-sizing`).

## Tranche `Projects/View`

| Fichier | Rôle |
| --- | --- |
| `ProjectsOverview` | Projets, sujets, tâches, lignes du fil, d'après le tableau et le catalogue |
| `ProjectsViewState` | Entrée du rail, sujet et tâche ouverts ; gardés en mémoire |
| `ProjectsViewOpener` | Répond à `ProjectsViewRequested` : ouvre la fenêtre `Projects.View` |
| `ProjectsView` | Le composant Razor, son CSS et ses textes |
| `SubjectAnswer` | Le préfixe `T3>` d'un message |
| `ProjectOffer`, `ProjectsViewOptions` | La proposition de faire un projet, ses seuils, les refus et les reports |
| `ThreadHomes` | Dans quel sujet un message est montré aujourd'hui |
| `UserSubject` | Un sujet fait par l'utilisateur, et sa clé |
| `KeptMessages` | Les messages écrits pendant que Jarvis est occupé, envoyés au repos |
| `ProjectsViewPage` | La page de réglages « Vue des projets » : les seuils de la proposition |

Noyau : `IProjectCatalog.OwnerOf` ; `DialogRequest.Maximized`, que l'hôte Windows applique à la fenêtre et que
l'hôte Web traduit par une couche plus large. La tranche ne référence ni `Projects/Catalog` ni `Tasks/Board` :
elle passe par `IProjectCatalog`, `ITaskBoard` et `SettingsWindowRequested`.

## Choix provisoires de ce chantier

À confirmer par Benoit :

1. (Remplacé par l'ADR 0031, construit au chantier 36.) La vue était une fenêtre ordinaire ouverte agrandie,
   avec sa barre de titre ; pas la barre d'état de la maquette (modèle, sessions, dépense, heure).
2. Elle rouvre sur la dernière entrée du rail, oubliée à l'arrêt de Jarvis ; la première fois sur « Tous les
   projets ».
3. Le nom d'un sujet est le nom de sa branche ; une tâche sur la branche principale va dans « Sans sujet ».
   Pas encore d'étiquette (PR, issue) ni de titre choisi.
4. Dans Général, les tâches d'un même dossier ou dépôt forment un sujet.
5. « À traiter » compte les tâches qui attendent. Le badge de l'orbe compte les demandes d'accord ouvertes : les
   deux nombres peuvent différer.
6. « + » et la carte d'un dossier sans projet ouvrent la page « Projets » des réglages.
7. « Retrouver » cherche dans les tâches du projet ouvert seulement ; pas de Ctrl+K.
8. (Remplacé au chantier 32 : l'agent se choisit dans le fil.) L'agent affiché était toujours « Projet ».
   (ADR 0025 : un seul agent de projet).
9. Un message écrit dans un fil est un tour ordinaire de la conversation, étiqueté : il n'y a pas une
   conversation séparée par sujet, et la mémoire de conversation le voit comme les autres.
10. (Décidé le 30 novembre 2026 : la réponse est gardée et remise à la fin.) La fin de la session est
    annoncée, puis la session reprend avec la réponse : deux annonces de fin pour la même tâche. Une reprise
    qui échoue n'est dite que dans le journal de la tâche.
11. (Construit au chantier 32.) Pas de choix de l'agent dans le fil, et rien à la voix (« pour la tâche 3 »).
12. (Décidé le 30 novembre 2026 : une page de réglages.) Les seuils ont leur propre page « Vue des projets »
    et non un bloc dans la page « Projets » : cette page appartient à une autre tranche (`Projects/Catalog`).
13. « Plus tard » vaut 7 jours. « Changer le dossier » mène à la page « Projets » au lieu d'un champ dans la
    carte.
14. Un message écrit au sujet de Général (sans `T3>`) suit, après la création du projet, la tâche la plus
    récente au moment où il a été écrit.
15. La proposition n'est montrée que dans « Général » (le panneau et le fil du sujet) ; Jarvis ne la dit pas à voix haute et
    l'orbe ne la signale pas.
16. (Construit au chantier 33.) Un sujet fait à la main ne se renomme pas et ne se supprime pas encore (les
    archives ne sont pas construites) ; un sujet d'un projet supprimé n'est plus montré mais reste dans les réglages.
17. Une session Claude Code lancée **à la main** garde le sujet de sa branche : seuls les travaux lancés par
    Jarvis depuis un fil prennent le sujet de ce fil.
18. Le journal d'une tâche garde l'outil et sa cible, pas le détail du travail (ni contenu écrit, ni sortie des
    commandes) ; 500 lignes de 500 caractères au plus par tâche.
19. Une commande `Bash` est notée en entier dans le journal (coupée à 500 caractères), sauf si elle ressemble
    à un secret.
20. Les fichiers d'une tâche sont une liste de chemins : pas de lien pour les ouvrir, pas d'aperçu.
21. Tant que le tableau ne garde aucune tâche, les journaux restants ne sont pas effacés (un tableau vide peut
    être un tableau pas encore lu).
22. L'agent choisi vaut pour tous les fils tant que Jarvis tourne ; il est oublié à l'arrêt.
23. Le bouton « Parler » pendant que Jarvis écoute, réfléchit ou parle fait ce que fait un clic sur l'orbe
    (il annule l'écoute ou coupe la réponse) : ce qui est dit n'est pas gardé comme un message écrit.
24. « Pour la tâche 3 » n'est compris qu'au début de la phrase, et seulement pour un tour lancé par le bouton
    « Parler » d'un fil : dit après « Hey Jarvis », c'est une phrase ordinaire.
25. Un numéro mal entendu (une tâche que le sujet n'a pas) n'est pas refusé à voix haute : la phrase entière
    va au sujet.
26. Dans le fil du projet, « un mot de l'agent quand un sujet avance » est la ligne du tableau des tâches
    (début, attente, fin), pas une phrase écrite par un modèle.
27. L'agent du projet ne reçoit pas l'avancement des sujets dans sa demande : il a ses outils (sessions Claude
    Code, fichiers) et la mémoire du projet.
28. Les conversations des sujets ne sont pas recopiées dans le fil du projet : on y voit ce qui avance, et un
    clic mène au sujet.
29. « Archives » réunit ce que l'utilisateur a archivé et les sujets terminés depuis plus de 7 jours ; seuls
    les premiers ont « Restaurer ».
30. Un sujet qui a des tâches ne se supprime pas (ses tâches sont celles du tableau) : il s'archive.
31. Supprimer un sujet ne supprime pas ce qui a été écrit dans son fil.

## Pas encore construit

- Le journal d'une session lancée à la main, et les fichiers créés par une commande (section 5).

## Non vérifié

- Rien n'a tourné sur Windows : la fenêtre agrandie, le double-clic réel et son délai.
- Aucune session Claude Code réelle : les tâches viennent des sessions simulées de l'hôte Web. En particulier,
  `claude --resume` avec un message n'a jamais été lancé pour de vrai depuis Jarvis.
- « Pour la tâche 3 » n'a jamais été dit dans un vrai micro : ce que Whisper écrit pour cette phrase (accents,
  ponctuation, numéro en lettres) n'est connu que par les essais sur du texte.

## Tests

- Unitaires : `ProjectsOverviewTests` (regroupement, numéros, fil, Général, dossier sans projet) ;
  `SubjectAnswerTests` (préfixe `T3>`) ; `ConversationEngineTests` (l'agent « Projet » répond dans le fil d'un
  projet, la ligne du sujet et de la tâche, les messages d'un fil) ; `AssistantStateMachineTests` (l'adresse
  suit le tour).
- Playwright : `ProjectsViewTests` (double-clic, session sans projet, tâche qui attend, projet créé depuis la
  vue, message écrit dans le fil d'un sujet et `T1>` vers une session lancée à la main) ; `ClaudeTasksTests`
  (`T1>` reprend une session terminée lancée par Jarvis).
- `UserSubjectTests` (clé, sujet sans tâche, tâches de sa clé) et le scénario Playwright du nouveau sujet
  (création, message, travail remis à Claude Code qui devient sa tâche T1).
- `ProjectOfferTests` (seuils, dossier proposé, refus, report, messages qui suivent les tâches) et le scénario
  Playwright de la proposition (quatre sessions terminées, création, fil qui suit, « Plus tard »).
- Unitaires de la reprise : `ClaudeTaskRunnerTests` (reprise, session en cours, session à la main, reprise
  qui échoue) et `ConversationEngineTests` (aucun modèle appelé, la phrase, le repli sur l'agent local).

- `KeptMessagesTests` (envoi au repos, attente dans l'ordre, retrait, texte non pris renvoyé, limite de 20) et
  le scénario Playwright du message écrit pendant que Jarvis écoute ; `ProjectsViewOptionsTests` et le scénario
  de la page des seuils ; `ClaudeTaskRunnerTests` (réponse gardée puis remise, session arrêtée, limite de 10)
  et le scénario Playwright d'une réponse gardée pour une session qu'on arrête.
- Parler et choisir l'agent : `SpokenTaskTests` (les phrases comprises ou non), `SubjectTasksTests` (le numéro
  de la bande), `AssistantStateMachineTests` (l'activation porte le fil), `ConversationEngineAgentsTests` (tour
  parlé rangé dans le fil, tâche nommée, agent choisi) et le scénario Playwright « ce qui est dit depuis un
  fil ».
- Fil du projet et archives : `SubjectMarksTests` (renommer, archiver, supprimer, ordre dans la vue, réglages
  refusés), `ConversationEngineAgentsTests` (demande écrite dans le fil du projet, travail sans sujet) et deux
  scénarios Playwright (le fil du projet ; un sujet renommé, archivé, restauré, supprimé).
- Journal : `TaskLogTests` (ordre, redémarrage, coupe, masque, limite, effacement avec la tâche),
  `ToolNoteTests` (ce qu'on garde de chaque outil), `ClaudeTaskRunnerTests` (les lignes écrites par une
  session) ; le scénario Playwright du nouveau sujet ouvre le fil de la tâche (fichier `NOTES.md`, journal
  déplié puis replié, contenu jamais montré) et celui de la session à la main vérifie « pas de journal ».
- Finitions : le scénario Playwright du fil qui suit (fenêtre basse, fil remonté, « Nouvelles lignes ») ;
  celui de la demande d'une session autorisée depuis sa carte d'« À traiter » ; celui de la proposition passe
  par la carte courte du panneau puis la grande carte du fil. Unitaires : `ProjectsOverviewTests` (dépôt d'un
  projet, branche d'un sujet) ; `GhPullRequestsTests` (lecture de la sortie de `gh`, réponse gardée, `gh`
  absent) ; le scénario Playwright de la PR d'un sujet.

## Vérifications sur Windows

1. Double-clic sur l'orbe : la vue s'ouvre agrandie ; un clic simple lance encore l'écoute après le délai.
2. Lancer Claude Code dans un dossier de projet : la tâche apparaît dans le projet, sous le sujet de sa
   branche.
3. Une permission demandée : le rail et « À traiter » la comptent, un clic ouvre le fil de la tâche.
4. La fenêtre sans cadre (chantier 36) : elle s'ouvre agrandie et la barre des tâches de Windows reste
   visible ; rien ne dépasse de l'écran et aucun liseré clair n'apparaît ; tirer la barre déplace la fenêtre
   (et la restaure si elle était agrandie), un double-clic l'agrandit ou la restaure ; les bords la
   redimensionnent ; Win+flèches l'ancre ; réduire puis double-clic sur l'orbe la ramène agrandie ; même chose
   sur un second écran d'échelle différente.
5. L'orbe dans la vue (chantier 37) : à l'ouverture de la vue l'orbe flottante disparaît et l'orbe est dans
   l'en-tête ; elle s'anime comme l'autre (écoute, parole) ; réduire ou fermer la vue ramène l'orbe flottante
   à sa place ; une orbe cachée par l'icône de la zone de notification reste cachée après la vue ; clic droit
   sur l'orbe de la vue : l'éventail s'ouvre au bon endroit.
6. La PR d'un sujet (chantier 47) : avec `gh` installé et connecté, un sujet sur une branche qui a une PR
   montre « PR <n> » dans le panneau et « PR <n> · ouverte » au centre ; sans `gh`, rien et aucun message ;
   le journal note une fois que `gh` manque.
