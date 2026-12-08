# ADR 0032 : Jarvis appelle le téléphone, heures de silence, repli, NIP et journal des appels (complète 0009, 0023, 0025, 0029 et 0030)

## Statut

**Accepté** par Benoit le 2026-12-08. Proposé le même jour (chantier `stage5/adr-0032-calls`), première pièce
de la série `stage5`, avec six questions (marquées « question N »). Réponse de Benoit : « 5. b ; pour le reste, je
suis d'accord avec tes recommandations » : aucune nouvelle tentative après un appel manqué (section 5), les
recommandations ailleurs. Les points marqués « provisoire » sont des choix d'application qu'il peut changer.

- **Source :** demande de Benoit du 2026-12-08 (« c & d en parallèle » : l'ADR de l'étape 5 en même temps que la
  fin de la vue des projets). Récits US5.1 à US5.9 du
  [document de conception](../plans/design.md#étape-5--appels-entre-jarvis-et-lapplication-android).
- **Complète :** [ADR 0009](0009-permission-and-confirmation-model.md) (l'accord pendant un appel) ;
  [ADR 0023](0023-confirmation-request-in-a-turn.md) (une demande ouverte peut faire sonner le téléphone) ;
  [ADR 0025](0025-task-agents-and-their-memories.md), section 12 (le mode « Appel » ouvert par Jarvis) ;
  [ADR 0029](0029-phone-voice.md), section 4 (salutation au décroché, appel lancé par le PC) ;
  [ADR 0030](0030-phone-service-and-notifications.md) (la notification devient la première marche avant l'appel).
- **Ne décide pas :** les niveaux d'urgence d'une tâche (US3.13, étape 3, pas encore construite) ; l'écoute
  permanente (US4.9, essai E10) ; un appel vers un téléphone qui ne joint pas le PC (aucun service externe,
  ADR 0028).

## Contexte

L'étape 4 a fait la moitié des appels : depuis le téléphone, l'icône « Téléphone » ouvre le mode « Appel »
(ADR 0029), déclaré à Android comme un appel autogéré (`ConnectionService`, chantier 4 de l'étape 4) ; un service
au premier plan garde le lien et notifie les demandes d'interaction après 5 minutes sans activité au PC
(ADR 0030).

Il reste l'autre sens : Jarvis qui fait sonner le téléphone quand une tâche est bloquée sur une décision
(US5.3), avec des heures de silence (US5.4), un repli quand personne ne répond (US5.5), une protection des
actions sensibles pendant l'appel (US5.6) et un journal des appels (US5.8). Le seul transport permis est le lien
maintenu : faire sonner un téléphone verrouillé sans service externe de notification est le point que l'essai
E10 devait vérifier.

## Décision

### 1. Ce qui fait sonner le téléphone (question 1)

- Une **demande d'interaction** (ADR 0023) déjà notifiée au téléphone (ADR 0030, section 3) et **toujours ouverte
  10 minutes après la notification** fait sonner le téléphone. La notification est la première marche, l'appel la
  seconde.
- Une annonce (ADR 0024) ne fait jamais sonner : elle reste une notification.
- Le niveau « appel » d'une tâche et les alertes de niveau urgent (US3.13) s'ajouteront avec l'étape 3 ; ils
  sonneront sans attendre les 10 minutes.
- **Provisoire :** le délai de 10 minutes se règle dans la section « Téléphones » des paramètres du PC ; « jamais »
  coupe les appels de Jarvis.

### 2. Comment le téléphone sonne

- Le PC envoie `Ring(appel)` par le lien maintenu. Le service au premier plan (ADR 0030) déclare un **appel
  entrant autogéré** à Android (`TelecomManager.addNewIncomingCall` sur le compte « Jarvis » du chantier 4 de
  l'étape 4) et montre une notification d'appel (`Notification.CallStyle.forIncomingCall`) avec une intention plein
  écran : le téléphone sonne avec la sonnerie d'appel, **en plein écran même verrouillé**, avec **« Accepter »** et
  **« Refuser »**. La voiture et un casque Bluetooth voient l'appel entrant et peuvent le prendre.
- Permission `USE_FULL_SCREEN_INTENT` : permise à une appli d'appel déclarée à Android. Si Android la retire, la
  notification d'appel s'affiche en haut de l'écran sans plein écran ; l'écran des paramètres de l'appli le dit.
- **« Accepter »** : le téléphone répond `AnswerCall`, ouvre le mode « Appel » de l'ADR 0029 sur ce téléphone, et
  Jarvis expose la situation (le résumé de la demande, qui la demande, pour quel projet), puis écoute la réponse.
- **« Refuser »** : `DeclineCall` ; l'appel est journalisé « refusé », la demande reste ouverte et la notification
  reste (pas de nouvelle tentative après un refus).
- **Provisoire :** une sonnerie dure 30 secondes, puis l'appel est « manqué ».
- **Pas d'essai avant (question 2) :** on construit sur cette piste, et l'essai E10 se fait pendant la recette
  sur le téléphone de Benoit, en lisant les journaux (`Telecom:`). Si un téléphone verrouillé ne sonne pas par le
  lien maintenu, un nouvel ADR le dira.

### 3. Quels téléphones sonnent (question 3)

- **Tous les téléphones jumelés et joints** sonnent ensemble. Le premier qui accepte prend l'appel ; les autres
  arrêtent de sonner (`CancelRing`).
- Un téléphone déjà en appel avec Jarvis ne sonne pas : Jarvis lui expose la demande dans l'appel en cours, au
  prochain repos de la conversation.

### 4. Les heures de silence (question 4)

- **Une seule plage d'heures de silence** pour Jarvis : celle des annonces (`ClaudeCode/Announcements`, réglée
  aujourd'hui dans la page « Annonces » et par « je vais dormir ») vaut aussi pour les appels. Elle passe dans le
  noyau (contrat `IQuietTime`) pour que la tranche des appels la lise sans référencer celle des annonces
  (ADR 0002).
- Pendant les heures de silence, aucun appel : la demande reste une notification (US5.4). Le niveau urgent
  (étape 3) passera outre.
- Un appel déjà en cours n'est pas coupé quand la plage commence.

### 5. Le repli si personne ne répond (question 5)

- **Un seul appel** par demande (réponse de Benoit) : un appel manqué (personne n'a accepté) ou impossible
  (aucun téléphone joint) **n'est pas retenté**.
- Après cet appel, Jarvis n'appelle plus pour cette demande : la notification reste, la tâche reste en attente
  (« il ne décide jamais à la place de l'utilisateur », ADR 0023).
- Une demande fermée ailleurs (PC, notification) arrête aussitôt la sonnerie et les tentatives.
- **Provisoire :** un réglage de la section « Téléphones » permet d'ajouter des tentatives (0 par défaut, 5 au
  plus) et leur délai (5 minutes par défaut, de 1 à 30).

### 6. Protéger les actions sensibles pendant un appel (question 6)

- Pendant un appel, la voix seule ne suffit plus pour accorder une action **« Sensible »** (écriture,
  commande, script, ADR 0009) ni **« Critique »** (domotique de sécurité) : l'appel peut être entendu ou pris par
  quelqu'un d'autre.
- Jarvis dit ce qu'il va faire et demande le **déverrouillage du téléphone** : l'appli montre l'invite d'Android
  (`BiometricPrompt` avec empreinte, visage ou NIP du téléphone, `BIOMETRIC_STRONG | DEVICE_CREDENTIAL`). Réussie,
  elle vaut un accord par un canal fort (canal `phone-call`, avec le nom du téléphone).
- **Trois échecs** mettent fin à l'appel (US5.6) ; la demande reste ouverte et notifiée. L'annulation de l'invite
  compte comme un refus de l'action, pas comme un échec.
- Pas de NIP propre à Jarvis dit à voix haute : il serait entendu et écrit dans la transcription.
- Quand l'écran ne peut pas être touché (voiture), l'action attend : la demande reste ouverte et s'accorde plus
  tard depuis le téléphone ou le PC.

### 7. Le journal des appels (US5.8)

- Chaque appel, dans un sens ou dans l'autre, est écrit dans la base SQLite (ADR 0004) : début, sens (« Jarvis
  appelle » ou « l'utilisateur appelle »), appareil, durée, issue (**répondu**, **manqué**, **refusé**,
  **injoignable**), la demande qui l'a fait sonner, et les actions demandées pendant l'appel avec leur accord.
- Une page **« Appels »** dans la fenêtre de conversation du PC, et un écran « Appels » dans l'appli, lu par le
  lien. Chaque ligne s'efface, ou tout le journal (règle 9 de sécurité).
- **Provisoire :** gardé 90 jours.
- La transcription de l'appel s'ajoute à la conversation comme les autres tours (US5.7) ; le journal pointe vers
  elle.

### 8. La salutation et l'appel vu sur l'orbe (US5.1, US5.7)

- **Provisoire :** quand l'utilisateur appelle, Jarvis décroche avec une courte phrase fixe, sans le modèle (« Oui,
  Monsieur ? » / « Yes, sir? »), puis écoute. Quand Jarvis appelle, il ne salue pas : il expose la demande
  (section 2). Remplace le point provisoire de l'ADR 0029, section 4.
- L'orbe du PC et celle du téléphone montrent l'appel en cours (`CallStateChanged`, ADR 0029) ; pendant que le
  téléphone sonne, l'orbe du PC prend l'aspect « interaction requise » de l'ADR 0023.

### 9. Le noyau et le lien

- Nouveau contrat `IQuietTime` (`Kernel/Desktop`) : « est-ce l'heure du silence ? ». Mis en œuvre par
  `ClaudeCode/Announcements`, lu par la tranche des appels.
- Nouveaux messages `CallRingStarted`, `CallAnswered`, `CallDeclined`, `CallMissed` (avec l'appareil et la
  demande).
- Nouvelle tranche `Mobile/Calls` : le bureau des appels (quand sonner, tentatives, heures de silence), le journal
  et la page « Appels ». `Mobile/Link` reste le seul à parler au hub.
- `IOpenConfirmations` accepte le canal `ConfirmationChannels.PhoneCall`, fort.

Messages ajoutés au hub (`PhoneLinkContract`) :

| Sens | Message | Rôle |
| --- | --- | --- |
| PC → téléphones | `Ring(appel)` | Faire sonner : identifiant, demande, titre. |
| PC → téléphones | `CancelRing(id)` | Arrêter la sonnerie (pris ailleurs, demande fermée, 30 s écoulées). |
| Téléphone → PC | `AnswerCall(id)`, `DeclineCall(id)` | « Accepter » ou « Refuser ». `AnswerCall` rend `false` si un autre téléphone l'a pris. |
| PC → ce téléphone | `ConfirmOnPhone(demande)` | Montrer l'invite de déverrouillage pour une action pendant l'appel. |
| Téléphone → PC | `ConfirmResult(id, résultat)` | Réussi, échoué ou annulé. |
| Téléphone → PC | `GetCallLog(page)` | Lire le journal pour l'écran « Appels ». |

### 10. Les contrats natifs du téléphone

| Contrat | Android | Navigateur | Simulé |
| --- | --- | --- | --- |
| `IIncomingCall` | `addNewIncomingCall` sur le compte autogéré, notification `CallStyle` plein écran, sonnerie d'appel | Indisponible : la page montre une carte « Jarvis appelle » avec les deux boutons, sans sonnerie | Garde l'appel en mémoire ; boutons de test |
| `IPhoneUnlock` | `BiometricPrompt` (`BIOMETRIC_STRONG \| DEVICE_CREDENTIAL`) | Indisponible : l'action attend le PC | Réussi ou échoué au choix du test |

## Conséquences

- Jarvis peut joindre l'utilisateur loin du PC sans service externe, tant que le téléphone joint le PC.
- Une seule plage d'heures de silence pour tout Jarvis ; elle quitte la tranche des annonces pour le noyau.
- Pendant un appel, aucune action qui écrit ou touche la sécurité ne se fait à la seule voix.
- L'essai E10 se fait pendant la recette, pas avant : si la sonnerie d'un téléphone verrouillé échoue, une partie
  de cette décision change.
- Rien de cela n'a tourné sur un vrai téléphone.
