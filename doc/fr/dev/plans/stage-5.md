# Plan de la série de l'étape 5 : Jarvis appelle le téléphone

2026-12-08 · **Proposé**, en attente de la validation de Benoit (chantier `stage5/stage-5-plan`).

## But

À la fin de cette série, Jarvis fait sonner le téléphone quand une tâche est bloquée sur une décision, respecte
les heures de silence, n'insiste pas, protège les actions sensibles pendant l'appel par le déverrouillage du
téléphone, et garde un journal des appels. Ce sont les récits US5.3 à US5.8 du
[document de conception](design.md#étape-5--appels-entre-jarvis-et-lapplication-android), construits selon
l'[ADR 0032](../adr/0032-jarvis-calls-the-phone.md).

L'autre sens (l'utilisateur appelle Jarvis, US5.1 et US5.2) est déjà construit par l'étape 4 : icône
« Téléphone », mode « Appel » ([ADR 0029](../adr/0029-phone-voice.md)), appel déclaré à Android
(`ConnectionService`). US5.9 (seuls les téléphones jumelés) tient par le jumelage de l'étape 4 ; cette série
ajoute les tests qui le prouvent pour les nouveaux messages.

## Ce qui est déjà décidé

| Sujet | Décidé par | En une phrase |
| --- | --- | --- |
| Quand sonner, comment, quels téléphones, heures de silence, repli, déverrouillage, journal | [ADR 0032](../adr/0032-jarvis-calls-the-phone.md) | Demande encore ouverte 10 minutes après sa notification ; tous les téléphones joints ; un seul appel ; déverrouillage pour « Sensible » et « Critique » |
| Demande d'interaction, aucun délai, Jarvis ne décide jamais | [ADR 0023](../adr/0023-confirmation-request-in-a-turn.md) | La demande reste ouverte tant que personne n'y répond |
| Mode « Appel » du téléphone, voix dans les deux sens | [ADR 0029](../adr/0029-phone-voice.md) | `StartCall`, `ListenNow`, `PlayVoice`, `CallChanged` existent |
| Service maintenu et notifications | [ADR 0030](../adr/0030-phone-service-and-notifications.md) | `PhoneNoticeDesk` notifie après 5 minutes sans activité au PC ; la notification est la première marche avant l'appel |
| Lien, contrats natifs à trois mises en œuvre, page `/mobile` | [ADR 0028](../adr/0028-android-app-and-mobile-web-version.md) | Android, navigateur, simulé |

Aucun essai ne se fait avant : l'essai E10 (sonner un téléphone verrouillé par le seul lien maintenu) se fait
pendant la recette, en lisant les journaux (ADR 0032, section 2, question 2).

## Branches et fusion

- Série `stage5`, branche de base `stage5/base`, partie de `main` le 8 décembre 2026. L'ADR 0032 y est déjà
  (PR 109).
- Un chantier par branche `stage5/<n>-<sujet>`, une PR par chantier vers `stage5/base`.
- Un agent fusionne lui-même sa PR dans `stage5/base` quand la construction et les tests sont verts. Seul
  Benoit fusionne dans `main`.
- Le projet Android (`Kazo.Jarvis.Mobile`) ne se construit pas dans le conteneur (pas de SDK Android) : son
  vert vient de la tâche CI « Build the Android app ».

## Ce que chaque chantier doit livrer

Les huit points du [plan de l'étape 1](stage-1.md#ce-que-chaque-chantier-doit-livrer) et les trois du
[plan de l'étape 2](stage-2.md#ce-que-chaque-chantier-doit-livrer) valent tels quels. S'y ajoutent :

12. Chaque contrat natif du téléphone a ses trois mises en œuvre : Android, navigateur (page `/mobile` de
    l'hôte Web) et simulée (ADR 0028, section 4).
13. Tout message du hub ajouté a un test qui prouve qu'un appareil non jumelé ou révoqué ne peut ni l'envoyer
    ni le recevoir (US5.9).
14. Chaque décision du chantier (sonner, ne pas sonner, arrêter, accepter, refuser, déverrouiller) écrit une
    ligne au journal du PC, et le téléphone écrit la sienne (lue au PC sous `[phone <nom>]`), pour que la
    recette se lise dans un seul fichier.
15. Rien n'a tourné sur un vrai téléphone tant que la recette n'est pas faite : la PR le dit.

## Vue d'ensemble

| N° | Chantier (branche `stage5/…`) | Récits | ADR 0032 | Dépend de | Taille |
| --- | --- | --- | --- | --- | --- |
| 0 | `adr-0032-calls` : l'ADR | — | tout | — | fait (PR 109) |
| 1 | `1-quiet-time` : heures de silence dans le noyau | US5.4 | 4, 9 | — | S |
| 2 | `2-ring-desk` : le bureau des appels sur le PC | US5.3, US5.5, US5.9 | 1, 3, 5, 9 | 1 | L |
| 3 | `3-incoming-call` : le téléphone sonne | US5.3 | 2, 10 | 2 | L |
| 4 | `4-call-exposes-request` : Jarvis expose la demande, salutation, orbe | US5.1, US5.3, US5.7 | 2, 3, 8 | 3 | M |
| 5 | `5-phone-unlock` : déverrouillage pendant l'appel | US5.6 | 6, 10 | 4 | L |
| 6 | `6-call-log` : journal des appels, PC et téléphone | US5.8 | 7 | 2 | M |
| 7 | `7-acceptance` : recette sur le PC et le téléphone de Benoit, essai E10 | toutes | — | 1 à 6 | M |

Les chantiers 6 et 3 à 5 ne dépendent pas l'un de l'autre : le journal peut se faire en parallèle, une fois
le chantier 2 fusionné.

## Chantiers

### 1. Heures de silence dans le noyau (`stage5/1-quiet-time`)

- Nouveau contrat `IQuietTime` dans `Kernel/Desktop` : « est-ce l'heure du silence ? », « y a-t-il des heures
  réglées ? », la fin de la période en cours, et un évènement `Changed`.
- `ClaudeCode/Announcements` le met en œuvre avec sa `QuietTime` existante (plage des réglages + « je vais
  dormir ») ; rien ne change pour les annonces.
- Le réglage reste dans la section `ClaudeCode.Announcements` et la page « Annonces » (ADR 0032, section 4 :
  une seule plage).
- Tests : la mise en œuvre répond comme avant ; le contrat est enregistré par la tranche des annonces.

### 2. Le bureau des appels (`stage5/2-ring-desk`)

- Nouvelle tranche `Mobile/Calls`, avec `PhoneRingDesk` : suit la demande ouverte (`IOpenConfirmations`) et la
  notification envoyée par `PhoneNoticeDesk` (le moment de la notification passe par un message du noyau, pas
  par une référence entre tranches) ; 10 minutes plus tard, si la demande est toujours ouverte, qu'aucune heure
  de silence ne court (`IQuietTime`) et qu'un téléphone est joint, il fait sonner.
- Un seul appel par demande ; réglage provisoire des tentatives (0 par défaut, 5 au plus) et de leur délai
  (5 minutes, de 1 à 30) ; délai avant l'appel (10 minutes, « jamais » coupe les appels). Section
  `Mobile.Calls` de `config.json`, réglée dans la page « Téléphones ».
- Sonnerie de 30 secondes, puis « manqué » ; premier téléphone qui accepte gagne, `CancelRing` aux autres ;
  demande fermée ailleurs : `CancelRing` aussitôt ; un téléphone déjà en appel ne sonne pas (le chantier 4 lui
  expose la demande).
- Messages du noyau `CallRingStarted`, `CallAnswered`, `CallDeclined`, `CallMissed` ; messages du hub `Ring`,
  `CancelRing`, `AnswerCall`, `DeclineCall` dans `PhoneLinkContract`, portés par le hub de
  `Kazo.Jarvis.Mobile.Server` comme les notifications.
- Tests unitaires avec `FakeTimeProvider` : délai, heures de silence, aucun téléphone (« injoignable »),
  premier qui accepte, refus, sonnerie écoulée, demande fermée pendant la sonnerie, tentatives réglées.
  Test du hub : un appareil non jumelé ne reçoit pas `Ring` et ne peut pas `AnswerCall`.

### 3. Le téléphone sonne (`stage5/3-incoming-call`)

- Contrat natif `IIncomingCall` (`Mobile.UI/Mobile/Native`) : Android = `TelecomManager.addNewIncomingCall` sur
  le compte autogéré « Jarvis » de l'étape 4, notification `CallStyle.forIncomingCall` plein écran, sonnerie
  d'appel ; navigateur = carte « Jarvis appelle » avec « Accepter » et « Refuser », sans sonnerie ; simulé =
  appel gardé en mémoire avec boutons de test.
- Le service maintenu (`JarvisLinkService`) reçoit `Ring` même quand l'appli est fermée ; « Accepter » ouvre le
  mode « Appel » de l'ADR 0029 sur ce téléphone ; « Refuser » envoie `DeclineCall`.
- Permission `USE_FULL_SCREEN_INTENT` : l'écran des paramètres de l'appli dit si Android l'a retirée.
- Tests Playwright sur `/mobile` : carte, Accepter, Refuser, carte retirée par `CancelRing`. L'APK se construit
  sur la CI.

### 4. Jarvis expose la demande (`stage5/4-call-exposes-request`)

- Appel accepté : Jarvis dit le résumé de la demande, qui la demande et pour quel projet, sans salutation, puis
  écoute la réponse ; « oui » / « non » suivent la demande de l'ADR 0023 pour la classe « Lecture » et les
  demandes qui ne sont pas des actions.
- Téléphone déjà en appel : la demande est exposée au prochain repos de la conversation.
- Appel lancé par l'utilisateur : phrase fixe « Oui, Monsieur ? » / « Yes, sir? » sans le modèle (provisoire,
  ADR 0032, section 8).
- Pendant que le téléphone sonne, l'orbe du PC prend l'aspect « interaction requise » ; l'orbe du téléphone et
  celle du PC montrent l'appel en cours (`CallChanged`, déjà là).

### 5. Déverrouillage pendant l'appel (`stage5/5-phone-unlock`)

- Contrat natif `IPhoneUnlock` : Android = `BiometricPrompt` (`BIOMETRIC_STRONG | DEVICE_CREDENTIAL`) ;
  navigateur = indisponible (l'action attend le PC) ; simulé = réussi ou échoué au choix du test.
- Pendant un appel, une action « Sensible » ou « Critique » n'accepte plus la voix : Jarvis dit ce qu'il va
  faire, le PC envoie `ConfirmOnPhone`, le téléphone répond `ConfirmResult` (réussi, échoué, annulé).
- Nouveau canal fort `ConfirmationChannels.PhoneCall` (`phone-call`) accepté par `IOpenConfirmations`.
- Trois échecs mettent fin à l'appel ; l'annulation vaut refus de l'action ; la demande reste ouverte et
  notifiée. Écran inaccessible (voiture) : l'action attend.
- Tests unitaires du point de décision : la voix seule est refusée pendant un appel pour « Sensible » et
  « Critique », acceptée pour les autres classes ; trois échecs ; annulation.

### 6. Journal des appels (`stage5/6-call-log`)

- Collection `Mobile.Calls` dans `jarvis.db` : début, sens, appareil, durée, issue (répondu, manqué, refusé,
  injoignable), demande, actions demandées avec leur accord, lien vers la conversation.
- Page « Appels » dans la fenêtre de conversation du PC ; écran « Appels » dans l'appli, lu par `GetCallLog`.
- Effacer une ligne ou tout le journal ; lignes de plus de 90 jours effacées au démarrage et chaque jour
  (provisoire).
- Tests unitaires du journal et de sa durée ; Playwright de la page « Appels » et de l'écran `/mobile`.

### 7. Recette de l'étape (`stage5/7-acceptance`)

- Sur le PC et le téléphone de Benoit : **essai E10** d'abord, téléphone verrouillé, écran éteint, appli
  fermée ; lire les lignes `Telecom:` et `[phone <nom>]` du journal du PC. Si le téléphone ne sonne pas, un
  nouvel ADR le dit avant de continuer.
- Puis : sonnerie après le délai (réglé à 1 minute pour l'essai), Accepter, Jarvis expose la demande, une
  écriture accordée par empreinte, trois échecs, Refuser, sonnerie manquée, heures de silence, deux téléphones
  si Benoit en a deux, journal sur le PC et dans l'appli, Android Auto si possible.
- `features.md` passe l'étape 5 dans « Disponibles », la mémoire du projet dit que la série est finie.
- Benoit fusionne `stage5/base` dans `main`.

## Vérifications sur le téléphone et Windows, en un coup d'œil

| Vérification | Chantier |
| --- | --- |
| Téléphone verrouillé, écran éteint, appli fermée : il sonne en plein écran (E10) | 3, 7 |
| Plein écran retiré par Android : la notification reste et l'écran des paramètres le dit | 3 |
| Accepter depuis la voiture ou un casque Bluetooth | 3, 7 |
| Jarvis expose la demande, sans salutation ; « Oui, Monsieur ? » quand on l'appelle | 4 |
| Empreinte, visage ou NIP du téléphone ; trois échecs coupent l'appel | 5 |
| Journal des appels sur le PC et dans l'appli, effacement | 6 |

## Questions ouvertes

Posées dans la conversation le 2026-12-08, avec une recommandation. Les réponses de Benoit s'écriront ici.

1. **Essai E10 plus tôt.** Faire sonner le téléphone verrouillé une première fois dès la fin du chantier 3,
   plutôt qu'à la recette ? (Recommandé : oui, un court essai par les journaux, parce que c'est le point le
   plus incertain et que les chantiers 4 et 5 en dépendent.)
2. **Ordre.** Journal des appels (chantier 6) en parallèle des chantiers 3 à 5 ? (Recommandé : oui, après le
   chantier 2.)

## Hors de cette série

Niveaux d'urgence d'une tâche et leurs appels sans attente (US3.13, étape 3). Écoute permanente sur le
téléphone (US4.9, essai E10 côté batterie). Appel vers un téléphone qui ne joint pas le PC (aucun service
externe, ADR 0028).
