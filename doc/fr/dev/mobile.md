# L'application Android et sa version web

Chantiers `stage4/1-mobile-skeleton` et `stage4/2-pairing`. Décision : [ADR 0028](adr/0028-android-app-and-mobile-web-version.md).
Récits : US4.1 à US4.3 (jumelage), US4.4, US4.6 et US4.12 du
[document de conception](plans/design.md#étape-4--application-mobile-android), en partie.

Ce premier chantier monte les projets du téléphone et le lien avec le PC : le téléphone montre l'orbe du PC,
envoie un texte, reçoit la réponse écrite et dit s'il joint le PC. Rien de natif encore : la voix, les
notifications et le service maintenu viennent aux chantiers suivants. Le second chantier ajoute le jumelage par code
QR et le serveur du PC ouvert au réseau local (section « Le jumelage »).

## Ce qui est construit

```
Téléphone (Kazo.Jarvis.Mobile.UI)                          PC
PhoneHome ── IPcLink ── SignalRPcLink ══ SignalR ══► PhoneLinkHub (Kazo.Jarvis.Mobile.Server)
   │  orbe (composant Orb de Features)                      │  jeton vérifié (IPairedPhones)
   │  fil des échanges, champ de texte                      ▼
   │                                                   PhoneLinkDesk (Features/Mobile/Link)
   │                                                        │  AssistantStateChanged ─► orbe du téléphone
   │                                                        │  TurnAnswered ─► échange du téléphone
   │                                                        │  texte du téléphone ─► TextSubmitted
```

| Projet | Contenu |
| --- | --- |
| `Kazo.Jarvis.Mobile.UI` | `PhoneApp` (écran de jumelage ou accueil), `Mobile/Link` (`IPcLink`, `SignalRPcLink`, `PinnedCertificate`), `Mobile/Home` (`PhoneHome`), `Mobile/Pairing` (`PhonePairingScreen`, `PcPairingClient`), `Mobile/Native` (`NativeAvailability`, `IPairedPcStore`, `IQrScanner`, `IDeviceName`), `Mobile/Texts` (`DeviceLanguage`) |
| `Kazo.Jarvis.Mobile.Server` | `PhoneLinkHub`, `PhoneLinkBroadcast`, `PhoneConnections`, `PhonePairingEndpoint`, `PhoneServer` (le serveur de l'hôte Windows), `PhoneServerCertificate`, `PhoneNetwork` |
| `Kazo.Jarvis.Mobile` | Hôte MAUI Blazor Hybrid pour Android : une `BlazorWebView` qui montre `PhoneApp` ; `SecurePairedPcStore`, `MauiDeviceName`, `GoogleQrScanner` |
| `Kazo.Jarvis.Features` | Tranches `Mobile/Link` (`PhoneLinkDesk`) et `Mobile/Pairing` (`PhoneRegistry`, `PhonePairing`, page « Téléphones ») |
| `Kazo.Jarvis.Kernel` | `PhoneLink/PhoneLinkContract`, `PhoneLink/PhonePairingContract`, `PhoneLink/IPairedPhones`, `PhoneLink/IPhoneServer`, `PhoneLink/PhoneServerOptions`, message `TurnAnswered` |

## Écart avec l'ADR 0028

L'ADR dit que le hub est une tranche de `Features` (section 3). La tranche existe (`Features/Mobile/Link`), mais
la classe SignalR `PhoneLinkHub` vit dans un petit projet à part, `Kazo.Jarvis.Mobile.Server`. Raison : le hub
dépend d'ASP.NET Core (`Microsoft.AspNetCore.App`), et le téléphone référence `Features` pour ses composants
d'affichage ; Android ne peut pas charger une bibliothèque qui dépend d'ASP.NET Core. La tranche garde tout ce qui
n'est pas du réseau ; le projet du hub ne fait que transporter.

## Nouveau message du noyau : `TurnAnswered`

Aucun message ne portait la réponse écrite d'un tour (`TurnRecorded` ne porte que les mots de l'utilisateur, exprès).
`ConversationEngine` publie maintenant `TurnAnswered` quand une réponse est complète, que la demande soit parlée ou
écrite. Il ne sert qu'à montrer : la réponse peut citer un texte venu de l'extérieur, donc personne ne la prend pour
une instruction (ADR 0009, principe 2).

## La version web

L'hôte Web de test sert le téléphone sous `/mobile` (page `Components/Pages/Mobile.razor`). Le `SignalRPcLink` de
cette page joint le hub du même hôte avec le jeton du téléphone simulé (`SimulatedPhone`, ajouté au vrai registre au
démarrage) : le lien réel est donc testé. `/mobile?paired=false` ouvre l'écran de jumelage ; le jumelage passe par la
vraie requête de jumelage du même hôte, en HTTP (le serveur HTTPS est testé à part). Pour la voir : `dotnet run --project src/Kazo.Jarvis.Web`, puis http://localhost:5180/mobile dans un
navigateur réduit à la taille d'un téléphone.

Tests Playwright : `MobileTests` (fenêtre de 412 × 915, tactile) : le téléphone joint le PC et montre l'orbe ; un
texte reçoit sa réponse écrite ; l'orbe du téléphone suit le PC et une demande parlée sur le PC apparaît sur le
téléphone. Tests unitaires : `PhoneLinkDeskTests`, et `PhoneDisplayComponentsTests` pour la règle de l'ADR 0028,
section 1 (composants d'affichage permis : `Orb`, `OrbLight`, `OrbHighQuality`).

## Le jumelage (chantier 2)

```
PC : Réglages › Téléphones                               Téléphone : écran de jumelage
[x] Ouvrir le serveur ──► PhoneServer (Windows)           Scanner le code QR (Android) ─┐
    HTTPS, certificat du coffre, réseau local et VPN      ou adresse + code tapés ──────┤
[Jumeler un téléphone] ──► code QR :                                                    ▼
    adresses, code à 6 chiffres (5 min), empreinte ──► POST /phone-pair (code, nom du téléphone)
                                                         certificat vérifié par son empreinte
PhoneRegistry : empreinte SHA-256 du jeton au coffre ◄── jeton propre au téléphone ─► stockage sécurisé
Liste des téléphones, « Révoquer » ──► liens fermés aussitôt (PhoneConnections)
```

- **Serveur du PC** (`PhoneServer`, hôte Windows) : un second Kestrel, distinct du serveur local des hooks, **fermé
  par défaut** (`Mobile.Server.Open`), port 47822 réglable. Ouvert, il écoute sur toutes les adresses du PC mais
  coupe toute connexion qui ne vient pas du réseau local, d'un VPN (100.64.0.0/10, adresses IPv6 locales) ou du PC
  lui-même (`PhoneNetwork`). Il ne sert que le hub et la requête de jumelage. Un port pris est dit sur la page, il
  n'arrête pas Jarvis.
- **Certificat** : fait par Jarvis à la première ouverture (ECDSA P-256, 20 ans), gardé dans le coffre
  (`Mobile.ServerCertificate`). Le téléphone ne fait confiance qu'au certificat dont il a reçu l'empreinte SHA-256,
  pour HTTP et pour le WebSocket (`PinnedCertificate`). Une adresse tapée sans code QR garde le certificat vu à la
  première requête.
- **Jetons** : un par téléphone, tiré au jumelage et envoyé une seule fois. Le PC ne garde que son empreinte SHA-256
  au coffre (`Mobile.Phone.<id>`), comparée en temps fixe ; la liste (nom, date, dernière visite) est dans
  `config.json` (`Mobile.Phones`). La dernière visite s'écrit au plus une fois par heure.
- **Code** : 6 chiffres, valable 5 minutes, un seul téléphone, mort après 5 essais faux. La requête de jumelage ne dit
  jamais si un code est en cours.
- **Révocation** (US4.3) : le jeton n'ouvre plus rien et les liens ouverts de ce téléphone sont fermés aussitôt.
- **Téléphone** : `PhoneApp` montre l'écran de jumelage tant qu'aucun PC n'est gardé, puis l'accueil ; le lien suit un
  PC jumelé ou oublié sans redémarrer. Le bouton « Changer de PC » de l'accueil oublie le PC (après une révocation).
- **Fonctions natives** : `IPairedPcStore` (Android : `SecureStorage` ; Web : mémoire du circuit), `IQrScanner`
  (Android : lecteur de code de Google Play services, sans permission caméra pour l'application ; Web : indisponible,
  bouton grisé avec sa raison), `IDeviceName` (Android : nom de l'appareil).

Tests : `PhonePairingTests` (registre et code), `PhoneServerTests` (serveur HTTPS réel sur la machine : fermé par
défaut, certificat gardé, jumelage, mauvais code, mauvais certificat refusé avant l'envoi du code, révocation,
filtre d'adresses, port pris), `PcPairingClientTests` (adresse tapée), et Playwright `PhonePairingTests` (page
« Téléphones » et téléphone dans une fenêtre de téléphone : jumelage, révocation, mauvais code, bouton de lecture
grisé).

## L'APK

`Kazo.Jarvis.Mobile` n'est pas dans `Kazo.Jarvis.slnx`. La tâche CI « Build the Android app » installe la charge de
travail `maui-android`, construit l'APK de débogage et le garde comme artefact `kazo-jarvis-android-debug`
(14 jours). Sur le PC : `dotnet workload install maui-android`, puis
`dotnet build src/Kazo.Jarvis.Mobile -c Debug`, ou Visual Studio avec la charge de travail MAUI.

Pour essayer l'APK avec l'hôte Web de test : le lancer sur le PC, ouvrir sa page « Téléphones », cocher « Ouvrir »,
demander un code, puis dans l'émulateur Android taper l'adresse `http://10.0.2.2:5180` et le code. HTTP en clair
n'est permis que dans l'APK de débogage.

## Choix provisoires de ce chantier

1. ~~Adresse et jeton du PC dans les préférences Android~~ : remplacé par le jumelage (chantier 2).
2. ~~HTTP en clair permis sur Android~~ : seulement dans l'APK de débogage depuis le chantier 2.
3. Identité de l'application : `ca.kazo.jarvis`, titre « Jarvis », icône provisoire.
4. Orbe du téléphone en version légère, immobile au repos (batterie).
5. Textes du téléphone dans la langue de l'appareil (français, sinon anglais) ; dans l'hôte Web, la langue du PC
   simulé.
6. Le PC garde les 20 derniers échanges pour un téléphone qui se connecte ; l'historique stocké viendra plus tard.
7. Nouvel essai toutes les 3 secondes, sans fin, quand le PC ne répond pas ; le texte en cours reste dans le champ.
8. Une demande en attente compte pour une décision sur l'orbe du téléphone.
9. ~~Le serveur du PC n'est pas encore dans l'hôte Windows~~ : fait au chantier 2.

## Choix provisoires du chantier 2

1. Port 47822 par défaut (à côté du serveur local, 47821).
2. Certificat ECDSA P-256 valable 20 ans ; un certificat illisible est remplacé, et les téléphones doivent alors être
   jumelés de nouveau.
3. Plages permises : 10/8, 172.16/12, 192.168/16, 169.254/16, 100.64/10 (Tailscale et autres VPN), fe80::/10,
   fc00::/7 et le PC lui-même. Une connexion d'ailleurs est coupée sans réponse.
4. Code de 6 chiffres, 5 minutes, 5 essais.
5. Le nom du téléphone vient de l'appareil (60 caractères au plus) ; le nom du PC est son nom de machine.
6. Une adresse tapée sans `https://` prend HTTPS et le port 47822 ; sans code QR, le premier certificat vu est gardé.
7. « Changer de PC » oublie le PC sans confirmation.
8. Lecture du code QR par le lecteur de Google Play services (`Xamarin.GooglePlayServices.Code.Scanner`) ; sans
   Google Play, le jumelage se tape.

## Vérifications sur un vrai téléphone

Rien n'a tourné sur Android ni sur Windows : le conteneur de l'agent n'a ni le SDK Android ni Windows. À vérifier
avec Benoit : l'APK de la CI s'installe, l'application démarre sur l'écran de jumelage, le lecteur de code QR s'ouvre
et lit le code de la page « Téléphones » de l'hôte Windows, le pare-feu de Windows laisse passer le port 47822 (une
invite peut s'afficher à la première ouverture), le téléphone joint le PC en HTTPS par le Wi-Fi puis par le VPN, et
une révocation le coupe aussitôt.

## Chantier 3 : la voix sur le téléphone

Chantier `stage4/3-phone-voice`. Décision : [ADR 0029](adr/0029-phone-voice.md). Récits : US4.5 et US4.10, cœur
de US5.1, US5.2 et US5.7.

- **Message enregistré.** Toucher l'orbe enregistre sur le téléphone ; « Envoyer » envoie un WAV (PCM 16 bits,
  16 kHz, mono) au PC par un flux SignalR, « Annuler » le jette. Le PC le transcrit et répond comme à une demande
  parlée.
- **Appel en direct.** L'icône « Téléphone » démarre le mode « Appel » sur ce téléphone : le PC envoie `ListenNow`
  à chaque écoute, le téléphone ouvre son micro et envoie le son en direct (`StreamUtterance`), le PC trouve la fin
  de la phrase avec son détecteur, puis `StopListening`. « Raccrocher » termine l'appel. Pendant l'appel, l'écran
  propose combiné, haut-parleur et Bluetooth.
- **Seul l'appareil qui a écouté parle.** La voix d'un tour du téléphone part phrase par phrase en PCM 16 bits
  (`PlayVoice`) ; le PC reste muet.
- **Paramètres « Source audio »** (roue dentée) : mode audio de l'appel (télécommunication par défaut, ou média) et
  sortie de départ (combiné par défaut).

| Où | Quoi |
| --- | --- |
| Noyau | `ActivationRequested.Device`, `TurnStarted.Device` et `.Recording`, `ActivationSource.Phone`, entrées `RecordingSubmitted` et `StopRequested`, messages `CallStartRequested`, `CallEndRequested`, `CallStateChanged`, contrat `Audio/IDeviceAudio`, `PhoneWav`, `PhonePcm`, `PhoneVoiceClip`, `PhoneCallState` |
| `Features` | `Mobile/Link/PhoneVoiceDesk` (micro et sortie de chaque téléphone, `IDeviceAudio` ; le serveur du PC `PhoneServer` lui donne le chemin des téléphones par `Attach` quand il s'ouvre), `Conversation/Dialogue/CallDesk` ; `UtteranceListener` lit le micro de l'appareil du tour ou l'enregistrement ; `SpeechPlayer` joue sur la sortie de l'appareil du tour |
| `Mobile.Server` | Méthodes du hub (`SubmitRecording`, `StreamUtterance`, `StartCall`, `EndCall`, `Activate`, `Stop`, `VoicePlayed`), `PhoneConnections`, `PhoneVoiceChannel` |
| `Mobile.UI` | Contrats `Mobile/Native` (`IPhoneMicrophone`, `IPhoneSpeaker`, `IPhoneCallAudio`, `IPhoneSettings`) et leur version navigateur (`phone-audio.js`), `Mobile/Voice/PhoneRecording`, `Mobile/Settings/PhoneSettings` |
| `Mobile` (Android) | `Platforms/Android/Audio` : `AudioRecord`, `AudioTrack`, `AudioManager` (`MODE_IN_COMMUNICATION`, `setCommunicationDevice`, sinon haut-parleur et Bluetooth SCO avant Android 12), préférences |
| `Web` | `SimulatedPhoneAudio` (micro, haut-parleur et sorties simulés) ; `/mobile?native=browser` prend le vrai micro du navigateur |

Tests Playwright (`MobileTests`) : un message enregistré puis envoyé reçoit sa réponse, joue sur le téléphone et
pas sur le PC ; « Annuler » n'envoie rien ; l'icône « Téléphone » démarre un appel qui écoute le téléphone et répond
sans toucher l'écran, les sorties se choisissent, « Raccrocher » le termine ; les choix « Source audio » restent.
Tests unitaires : `PhoneTurnTransitionsTests`, `PhoneWavTests`, `PhoneVoiceDeskTests`, `CallDeskTests`,
`SpeechPlayerDeviceTests`, et deux cas de `UtteranceListenerTests`.

### Choix provisoires du chantier 3

1. L'enregistrement s'arrête seul après 60 secondes ; le PC refuse plus de 2 minutes.
2. Un téléphone perdu pendant la réponse perd la voix ; elle n'est pas rejouée sur le PC.
3. Jarvis ne salue pas en décrochant : il écoute tout de suite.
4. Un message envoyé pendant que Jarvis est occupé est refusé ; l'enregistrement reste et « Envoyer » peut être
   touché de nouveau.
5. Le téléphone attend la fin de chaque phrase avant que le PC envoie la suivante (délai de la phrase plus
   10 secondes au plus).
6. Dans le navigateur, la sortie de l'appel ne se choisit pas (le navigateur ne le permet pas) : les boutons sont
   grisés.
7. L'appel n'est pas encore déclaré à Android (`ConnectionService`) : il ne s'affiche pas sur l'écran d'Android
   Auto. C'est un chantier suivant.

### Vérifications sur un vrai téléphone (chantier 3)

Rien n'a tourné sur Android. À vérifier avec Benoit : la permission du micro, un message enregistré et sa réponse
dans le haut-parleur du téléphone, le délai, un appel en combiné, en haut-parleur et en Bluetooth, l'écho pendant
l'appel, et le son dans la voiture par Bluetooth (sans l'écran d'Android Auto).

## Chantier 4 : l'appel déclaré à Android (Android Auto)

Chantier `stage4/4-android-auto`. Décision : [ADR 0029](adr/0029-phone-voice.md), section 4 (point provisoire
« affichage de l'appel sur l'écran d'Android Auto »).

En mode télécommunication, l'appel de Jarvis est déclaré à Android comme un appel autogéré (*self-managed*) : un
compte téléphonique « Jarvis » et un `ConnectionService`. Android route alors le son comme pour un appel
téléphonique, et la voiture (Android Auto), un casque Bluetooth et les autres appareils de communication le voient,
prennent le son et peuvent raccrocher.

- `Platforms/Android/Telecom` : `JarvisCalls` (compte, appel placé, attente de la connexion 5 secondes au plus),
  `JarvisConnectionService` (service appelé par Android), `JarvisConnection` (l'appel vu par Android : raccroché
  ailleurs, route du son).
- `AndroidCallAudio` passe par la connexion quand l'appel est déclaré (routes et choix de la sortie par
  `CallAudioState`), sinon par `AudioManager` comme au chantier 3. Android refuse un appel autogéré avant Android 8,
  pendant un autre appel, ou sans service de téléphonie : l'appel continue alors avec le seul mode audio.
- Le contrat `IPhoneCallAudio` gagne deux événements : `EndedOutside` (la voiture, un casque ou Android a raccroché :
  l'écran raccroche aussi avec le PC) et `OutputsChanged` (un appareil Bluetooth arrive ou part).
- Permission `MANAGE_OWN_CALLS` (accordée à l'installation).
- **Journaux :** chaque décision est écrite (`Telecom:` et `Call audio:` dans le journal) : version d'Android, appel
  déclaré ou non et pourquoi, sortie choisie, état de l'appel, route du son, raccroché par qui.

Test Playwright : la voiture prend le son (la sortie passe à Bluetooth), puis raccroche, et l'appel se termine aussi
sur le PC (boutons de test de la page `/mobile` de l'hôte Web).

### Choix provisoires du chantier 4

1. L'appel est toujours déclaré en mode télécommunication, sans réglage pour le désactiver ; le mode média ne le
   déclare pas.
2. Le « numéro » affiché est `sip:jarvis`, le nom de l'appelant « Jarvis ».
3. Un casque filaire compte comme le combiné, comme dans l'application Téléphone d'Android.
4. L'appel n'était pas lié au service maintenu ; c'est fait au chantier 5 (type `microphone` pendant l'appel).

### Vérifications sur un vrai téléphone (chantier 4)

Dans la voiture : l'appel de Jarvis apparaît sur l'écran d'Android Auto et dans le Bluetooth, le son passe par la
voiture, le bouton de la voiture raccroche et le PC le voit. Hors de la voiture : un casque Bluetooth prend l'appel,
son bouton raccroche ; un vrai appel entrant pendant l'appel de Jarvis. Chercher `Telecom:` dans le journal.

## Chantier 5 : le service maintenu et les notifications

Chantier `stage4/5-phone-notifications`. Décision : [ADR 0030](adr/0030-phone-service-and-notifications.md).

**Côté PC**

- `IUserActivity` (`Kernel/Desktop`) : le temps depuis la dernière activité au PC. L'hôte Windows le lit de Windows
  (`GetLastInputInfo`, `SystemUserActivity`) ; l'hôte Web le simule (bouton « Leave the PC » de la page d'accueil).
- `PhoneNoticeDesk` (`Features/Mobile/Link`) : suit la demande ouverte (`IOpenConfirmations`) et les annonces
  (`AnnouncementToSay`), compte comme activité un tour commencé au PC (pas un tour du téléphone, ni une annonce), et
  envoie `Notify` aux téléphones une fois le PC inactif depuis le délai ; une demande fermée part en `Withdraw`. Il
  vérifie toutes les 15 secondes.
- Le délai se règle dans la page « Téléphones » du PC (section `Mobile.Notifications` de `config.json`, 5 minutes par
  défaut, 0 notifie tout de suite).
- Le hub gagne `AnswerConfirmation(id, approved, inApp)` ; l'instantané porte la demande ouverte.
- **Journaux :** `Phone notices:` (demande ouverte, attente avec le temps d'inactivité et le délai, envoi, retrait,
  annonce trop vieille, réponse d'un téléphone et si le PC l'a prise).

**Côté téléphone**

- `IPcLink` gagne `OpenRequest` et `AnswerConfirmationAsync` ; `SignalRPcLink` affiche et retire les notifications, et
  envoie au PC « Approuver » ou « Refuser » pressé dans une notification.
- `IPhoneNotifications` : Android (`AndroidPhoneNotifications`, trois canaux : lien, demandes, annonces ; boutons par
  `NoticeActionReceiver`), navigateur (aucune), simulé (page `/mobile` de l'hôte Web, avec les boutons).
- L'écran d'accueil montre la demande ouverte avec « Approuver » et « Refuser » ; l'écran des paramètres dit si les
  notifications sont refusées.
- Android : `JarvisLinkService`, service au premier plan démarré par `MainActivity`, avec la notification permanente
  (« Connecté à <PC> », « PC injoignable, nouvel essai… », « Non jumelé ») et « Quitter ». Le lien est un singleton
  qui appartient au service, plus à l'écran. Permissions `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_SPECIAL_USE`,
  `FOREGROUND_SERVICE_MICROPHONE`, `POST_NOTIFICATIONS` (demandée au premier lancement sur Android 13 et plus).
- **Journaux :** `Notices:` (lien), `Notifications:` (Android), `Kept service:` (service), avec l'identité de chaque
  demande pour suivre son trajet du PC au téléphone et retour.

Tests Playwright : une demande tapée sur le téléphone attend pendant que le PC est utilisé (l'appli la montre, aucune
notification), part au téléphone quand l'utilisateur quitte le PC, et s'approuve depuis la notification ; une demande
critique n'a que « Refuser » dans la notification et s'approuve dans l'appli ouverte.

### Écarts avec l'ADR 0030

1. Deux canaux au journal plutôt qu'un : `phone` (la notification, suffit pour « Sensible ») et `phone-app` (l'appli
   ouverte, canal fort qui approuve aussi « Critique »). Le point de décision vérifie le canal lui-même, comme pour la
   voix (ADR 0023, section 4) ; un seul canal `phone` l'aurait obligé à croire la tranche de confirmation.
2. `AnswerConfirmation` porte un troisième argument, `inApp`.
3. Pas de contrat `IPhoneLinkService` : seul Android a un service, démarré par `MainActivity` ; le navigateur et le
   simulé n'en ont pas besoin.

### Choix provisoires du chantier 5

1. La notification d'une demande critique porte « Refuser » (refuser ne demande pas de canal fort) ; « Approuver » n'y
   est pas.
2. L'écran du téléphone montre la demande ouverte dès qu'elle s'ouvre, même PC actif : le badge de l'orbe change, et
   le téléphone relit l'instantané. Seule la notification attend l'inactivité.
3. Toute demande fermée part en `Withdraw` à tous les téléphones, notifiée ou non, pour que l'écran de l'appli la
   retire aussi.
4. Un texte tapé sur le téléphone est reconnu comme tour du téléphone s'il démarre dans les 10 secondes avec le même
   texte.
5. Un bouton de notification pressé quand Android a tué l'appli est perdu (journal `Jarvis.Notices`) : la demande
   reste ouverte sur le PC et dans l'appli.
6. « Quitter » ferme le lien, retire les notifications et termine le processus de l'appli.
7. Les textes des notifications Android sont en français ou en anglais selon la langue du téléphone.

### Vérifications sur un vrai téléphone (chantier 5)

Le service tient écran éteint plusieurs heures et après la perte puis le retour du Wi-Fi ; Android ne le tue pas
(surtout sur les téléphones à économie d'énergie agressive) ; la notification permanente dit l'état du lien ;
« Quitter » ferme tout. Une demande arrive écran éteint après 5 minutes sans activité au PC ; « Approuver » demande
de déverrouiller ; « Refuser » marche verrouillé ; une demande critique ouvre l'appli. Le micro reste ouvert écran
éteint pendant un appel (type `microphone`). Chercher `Kept service:`, `Notifications:` et `Notices:` dans le journal
du téléphone, `Phone notices:` dans celui du PC. Mesurer la batterie sur une journée.
