# Jarvis appelle le téléphone (étape 5)

Série `stage5`, d'après l'[ADR 0032](adr/0032-jarvis-calls-the-phone.md) et le
[plan de l'étape 5](plans/stage-5.md). Rien de cette page n'a tourné sur un vrai téléphone.

## Chantier 1 : une seule plage de silence (`stage5/1-quiet-time`)

Contrat `IQuietTime` du noyau (`Kernel/Desktop`), mis en œuvre par `QuietTime` de `ClaudeCode/Announcements` : les
heures de silence de la page « Annonces » et la période « je vais dormir » valent pour les annonces et pour les appels.

## Chantier 2 : le bureau des appels (`stage5/2-ring-desk`)

Tranche `Mobile/Calls`.

| Pièce | Rôle |
| --- | --- |
| `PhoneRingDesk` | Suit la demande ouverte depuis sa notification, fait sonner, prend « Accepter » et « Refuser », arrête la sonnerie |
| `PhoneCallsSlice` | Enregistre le bureau et ses deux messages écoutés |
| `PhoneCallOptions` (noyau, `Kernel/PhoneLink`) | Section `Mobile.Calls` de `config.json`, réglée dans la page « Téléphones » |
| `PhoneNoticeSent` (noyau) | Publié par `PhoneNoticeDesk` après chaque notification envoyée : le bureau des appels compte son délai à partir de là, sans référencer la tranche du lien |
| `CallRingStarted`, `CallAnswered`, `CallDeclined`, `CallMissed` (noyau, `Messages/Phone`) | Ce qui arrive à chaque appel, pour le journal (chantier 6) et la suite |
| `Ring`, `CancelRing`, `AnswerCall`, `DeclineCall` (`PhoneLinkContract`) | Messages du hub ; `PhoneRing` porte l'appel |

### Le parcours

1. `PhoneNoticeDesk` envoie la demande aux téléphones (après 5 minutes sans activité au PC, ADR 0030) et publie
   `PhoneNoticeSent`.
2. Si c'est la demande ouverte, le bureau note l'heure de l'appel : 10 minutes plus tard (réglable).
3. À l'heure dite, si la demande est toujours ouverte : rien pendant les heures de silence (`IQuietTime`), rien
   pendant un appel en cours (`CallStateChanged`) ; sinon `Ringing` : `PhoneLinkBroadcast` envoie `Ring` à chaque lien
   ouvert et rend la liste des téléphones. Aucune : appel « injoignable » (`CallMissed`, `Unreachable`).
4. Le premier `AnswerCall` prend l'appel ; les autres téléphones reçoivent `CancelRing` et un second `AnswerCall` rend
   `false`. `DeclineCall` arrête tous les téléphones, sans nouvelle tentative.
5. Après 30 secondes sans réponse : `CancelRing` à tous, `CallMissed` (`NoAnswer`). Nouvelle tentative seulement si le
   réglage en ajoute (0 par défaut).
6. Une demande fermée ailleurs pendant la sonnerie : `CancelRing` aussitôt, `CallMissed` (`RequestClosed`).

Chaque décision écrit une ligne `Phone calls: …` au journal du PC.

### Seuls les téléphones jumelés (US5.9)

Le hub ferme toute connexion sans jeton connu (étape 4) : un appareil non jumelé ne reçoit jamais `Ring` et ne peut
pas appeler `AnswerCall`. Le test `PhoneServerTests.Jarvis_rings_the_paired_phones_only_and_the_first_to_accept_takes_the_call`
le prouve sur le vrai serveur HTTPS.

### Choix provisoires du chantier 2

- Un appel dû pendant les heures de silence n'est pas fait plus tard : rien ne sonne à la fin de la plage.
- Un appel en cours sur le PC (pas seulement sur un téléphone) empêche aussi la sonnerie : l'utilisateur est là.
- Un téléphone qui se connecte pendant la sonnerie ne sonne pas.
- Un refus sur un téléphone arrête tous les téléphones.
- « Jamais » est une case « Jarvis peut appeler le téléphone » plutôt qu'une valeur du délai.

## Chantier 3 : le téléphone sonne (`stage5/3-incoming-call`)

| Pièce | Rôle |
| --- | --- |
| `IIncomingCall` (`Mobile.UI`, `Mobile/Native`) | Contrat natif : `Ring`, `Accept`, `Stop`, `CheckAsync`, et `Answered` quand « Accepter » ou « Refuser » est pressé hors de l'appli |
| `SignalRPcLink` | Reçoit `Ring` et `CancelRing`, garde l'appel (`IPcLink.IncomingCall`), répond par `AnswerCall` ou `DeclineCall` (`AnswerIncomingCallAsync`) ; accepté et pris, il ouvre le mode « Appel » |
| `PhoneHome` | Carte « Jarvis vous appelle » avec le titre de la demande, « Refuser » et « Accepter » ; message si un autre téléphone a déjà pris l'appel |
| `PhoneSettings` | Ligne « Appels de Jarvis » : le téléphone peut-il sonner en plein écran |
| `AndroidIncomingCall` (Android) | Appel entrant autogéré sur le compte « Jarvis » (`TelecomManager.addNewIncomingCall`), sonnerie par la notification plein écran |
| `JarvisCalls`, `JarvisConnection`, `JarvisConnectionService` (Android) | Connexion entrante (`OnCreateIncomingConnection`, `SetRinging`) ; « Accepter » depuis la voiture ou un casque (`OnAnswer`, `OnReject`) ; l'appel accepté devient l'appel du mode « Appel » au lieu d'en placer un nouveau |
| `IncomingCallNotice`, `CallActionReceiver` (Android) | Canal « Appels de Jarvis » (importance haute, sonnerie d'appel répétée), notification `CallStyle.forIncomingCall` dès Android 12, deux boutons avant ; « Refuser » par diffusion, « Accepter » ouvre l'appli |
| `MainActivity` (Android) | Ouverte par l'écran de sonnerie : s'affiche par-dessus l'écran verrouillé, « Accepter » répond à l'appel |
| `BrowserIncomingCall` | Navigateur : pas de sonnerie, la carte de la page suffit |
| `SimulatedIncomingCall` (hôte Web) | Pour les tests E2E : boutons `#simulated-ringing-accept` et `#simulated-ringing-decline`, bouton `#simulate-ring-now` de l'accueil |

Permission ajoutée : `USE_FULL_SCREEN_INTENT`. Le service maintenu (`JarvisLinkService`) garde le lien, donc `Ring`
arrive même l'écran fermé.

### Choix provisoires du chantier 3

- Quand Android refuse l'appel entrant (Android 7, autre appel en cours), la notification sonne seule.
- La notification disparaît d'elle-même après 40 s (le PC arrête la sonnerie à 30 s).
- « Accepter » ouvre l'appli par-dessus l'écran verrouillé ; elle cesse de s'y afficher dès qu'elle passe en arrière-plan.
  Le déverrouillage pour approuver une action sensible est le chantier 5.
- Un « Accepter » pressé alors que le PC a déjà donné l'appel à un autre téléphone arrête la sonnerie et l'appli le dit.

### Vérifié

Tests unitaires (`PhoneServerTests` : la sonnerie native du téléphone et l'arrêt des autres sur le vrai serveur HTTPS) et
E2E (`MobileTests` : refus et acceptation). Le code Android n'est compilé que par la CI ; **il n'a jamais tourné sur un
téléphone** : à vérifier à la recette (chantier 7), écran verrouillé, voiture et casque compris.

## Chantier 4 : Jarvis expose la demande (`stage5/4-call-exposes-request`)

| Pièce | Rôle |
| --- | --- |
| `CallDesk` (`Conversation/Dialogue`) | Écoute `CallAnswered` ; quand le téléphone qui vient de prendre l'appel ouvre le mode « Appel » (moins d'une minute après), la première phrase est la demande ouverte ; sinon « Oui, Monsieur ? » / « Yes, sir? », sans le modèle |
| `AnnouncementSubmitted.Device` (noyau) | La première phrase est un tour d'annonce dit sur le téléphone qui appelle, pas sur le PC |
| `CallListener` | Après la première phrase d'un appel, Jarvis écoute le téléphone, comme après une réponse |

La phrase de la demande : « Monsieur, la session « X » attend votre accord : <résumé>. Répondez sur le téléphone, avec
Approuver ou Refuser. » Les demandes de `IOpenConfirmations` sont toutes « Sensible » ou « Critique » : pendant un
appel elles ne s'approuvent jamais à la voix (ADR 0032, section 6), d'où la réponse sur le téléphone (la carte de
demande de l'accueil, canal `phone-app`). Le déverrouillage vient au chantier 5.

L'orbe du PC a déjà l'aspect « interaction requise » pendant la sonnerie : la demande ouverte le lui donne
(`InteractionOpened`, ADR 0023) du début à la fin, sonnerie comprise. L'appel en cours se voit sur les deux orbes par
`CallStateChanged` (étape 4).

### Choix provisoires du chantier 4

- La salutation et la demande ne sont dites qu'au repos ; si Jarvis parle déjà, l'appel écoute aussitôt, sans phrase.
- Seul l'appel lancé depuis le téléphone salue ; le bouton « Appeler » du PC ne change pas.
- La première phrase n'est pas écrite dans la conversation.
- Le projet de la demande n'est pas dit : la demande de confirmation ne le porte pas (seulement la session).

### Pas encore fait

- Une demande due pendant un appel déjà en cours n'est pas exposée au prochain repos : le téléphone ne sonne pas
  (chantier 2) et la carte de demande reste sur le téléphone.

## Chantier 5 : déverrouillage pendant l'appel (`stage5/5-phone-unlock`)

| Pièce | Rôle |
| --- | --- |
| `ConfirmationChannels.PhoneCall` (`phone-call`, noyau) | Canal fort : le téléphone de l'appel, déverrouillé ; le point de décision l'accepte pour « Sensible » et « Critique » |
| `IOpenConfirmations.AnswerFromCall` (noyau) | Fin de l'invite : déverrouillé approuve, annulé refuse, échec compté, indisponible laisse attendre |
| `ConfirmationOnPhoneRequested` (noyau) | Publié par `ConfirmationDesk` quand une demande s'ouvre pendant un appel depuis un téléphone, ou qu'un tel appel commence avec une demande ouverte |
| `ConfirmationDesk` | Suit `CallStateChanged` ; pendant l'appel, la voix n'approuve plus (`Listens` faux), la question dit « Déverrouillez le téléphone pour approuver. » ; trois échecs publient `CallEndRequested`, la demande reste ouverte |
| `PhoneNoticeDesk`, `PhoneLinkBroadcast`, `PhoneLinkHub` | `ConfirmOnPhone` au seul téléphone de l'appel ; `ConfirmResult(id, résultat)` en retour |
| `IPhoneUnlock` (`Mobile.UI`) | Contrat natif ; navigateur : indisponible ; simulé dans l'hôte Web (`SimulatedPhoneUnlock`) |
| `AndroidPhoneUnlock` (Android) | `BiometricPrompt` du système : biométrie forte ou code du téléphone dès Android 11, `setDeviceCredentialAllowed` sur Android 10, biométrie seule sur Android 9 ; une tentative par invite |
| `SignalRPcLink` | Reçoit `ConfirmOnPhone`, montre l'invite, envoie `ConfirmResult` ; après un échec, l'invite revient tant que l'appel est sur ce téléphone |

### Choix provisoires du chantier 5

- Une mauvaise empreinte ou un mauvais visage ferme l'invite et compte un échec ; le verrouillage d'Android
  (trop d'essais) compte aussi un échec.
- Sans écran devant (appli en arrière-plan, voiture), l'invite ne s'affiche pas : l'action attend le PC ou l'appli.
- Un téléphone sans code de verrouillage ne peut pas approuver pendant l'appel.
- L'invite déjà ouverte n'est pas fermée quand la demande se ferme ailleurs : son résultat arrive trop tard et est
  ignoré.

## Chantier 6 : le journal des appels (`stage5/6-call-log`)

Tranche `Mobile/Calls`, d'après l'[ADR 0032, section 7](adr/0032-jarvis-calls-the-phone.md#7-le-journal-des-appels-us58).

| Pièce | Rôle |
| --- | --- |
| `PhoneCallLog` | Écoute `CallRingStarted`, `CallAnswered`, `CallDeclined`, `CallMissed` et `CallStateChanged` ; écrit une ligne par appel ; efface une ligne ou tout ; efface les lignes de plus de 90 jours au démarrage puis chaque jour |
| `CallRecord` | Une ligne de la collection `Mobile.Calls` de `jarvis.db` : début, sens, issue, raison d'un appel manqué, téléphone (identité et nom), téléphones qui ont sonné, durée, demande (identifiant, titre, résumé), tentative, actions demandées |
| `CallLogPage` | Page « Appels » de la fenêtre des réglages (`PhoneCallOptions.LogPageKey`, juste après « Téléphones »), ouverte aussi par le bouton « Appels » de la fenêtre de conversation |
| `CallDirection`, `CallOutcome`, `CallAction`, `PhoneCallLogEntry`, `PhoneCallLogPage` (noyau, `Kernel/PhoneLink`) | Ce qui voyage vers le téléphone |
| `GetCallLog(page)` (`PhoneLinkContract`) | Message du hub : une page de `CallLogPageSize` (30) appels, du plus récent au plus ancien |
| `IPairedPhones.NameOf` (noyau) | Le nom donné par le téléphone au jumelage, gardé dans la ligne : le journal survit au jumelage |
| `PhoneCallsScreen` (`Kazo.Jarvis.Mobile.UI`, `Mobile/Calls`) | Écran « Appels » de l'appli, ouvert par l'icône à côté des paramètres ; lu par `IPcLink.GetCallLogAsync` |

### Ce qui est écrit

| Ce qui arrive | Ligne |
| --- | --- |
| `CallAnswered` | « Jarvis a appelé », répondu, téléphone qui a pris l'appel. Écrite aussitôt, sans durée ; quand ce téléphone parle avec Jarvis (`CallStateChanged` actif sur lui, chantier 4) puis raccroche, la ligne est réécrite avec la durée |
| `CallDeclined` | « Jarvis a appelé », refusé, téléphone qui a refusé |
| `CallMissed` `NoAnswer` ou `RequestClosed` | « Jarvis a appelé », manqué, avec la raison |
| `CallMissed` `Unreachable` | « Jarvis a appelé », aucun téléphone joint (rien n'a sonné) |
| `CallStateChanged` actif sur un téléphone, puis inactif | « Vous avez appelé », répondu, avec la durée ; écrite à la fin de l'appel |

Le début d'un appel de Jarvis est l'heure où les téléphones ont commencé à sonner. Le résumé de la demande vient de
`IOpenConfirmations` tant qu'elle est ouverte. Chaque ligne écrite ou effacée donne une ligne `Call log: …` au journal
du PC, sans le résumé de la demande.

### Seuls les téléphones jumelés (US5.9)

`GetCallLog` passe par le même hub : une connexion sans jeton connu est fermée avant de pouvoir demander. Le test
`PhoneServerTests.Only_a_paired_phone_reads_the_call_log` le prouve sur le vrai serveur HTTPS.

### Choix provisoires du chantier 6

- Gardé 90 jours (ADR 0032), effacé au démarrage puis toutes les 24 heures.
- La page « Appels » est une page de la fenêtre des réglages, ouverte depuis la fenêtre de conversation par un bouton
  « Appels » : la fenêtre de conversation n'a pas de pages à elle.
- L'écran de l'appli est en lecture seule : on efface sur le PC (un seul message ajouté au hub, comme le dit l'ADR).
- Un appel en mode « Appel » sur le PC (sans téléphone) n'est pas écrit : ce n'est pas un appel avec le téléphone.
- La durée d'un appel est le temps de parole (de l'acceptation au raccrochage), pas la sonnerie.
- Pas de lien cliquable vers la conversation : le début et la durée de la ligne en donnent la période.

### Pas encore fait

Les actions demandées pendant l'appel et leur accord (`CallRecord.Actions`) restent vides : le chantier 5 ne publie
aucun message de noyau avec l'issue d'une demande, il en faudra un (par exemple « demande fermée, avec son issue et
son canal ») pour que le journal les écrive.
