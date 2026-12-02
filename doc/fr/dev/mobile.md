# L'application Android et sa version web

Chantier `stage4/1-mobile-skeleton`. Décision : [ADR 0028](adr/0028-android-app-and-mobile-web-version.md).
Récits : US4.4, US4.6 et US4.12 du [document de conception](plans/design.md#étape-4--application-mobile-android),
en partie.

Ce premier chantier monte les projets du téléphone et le lien avec le PC : le téléphone montre l'orbe du PC,
envoie un texte, reçoit la réponse écrite et dit s'il joint le PC. Rien de natif encore : la voix, les
notifications, le jumelage et le service maintenu viennent aux chantiers suivants.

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
| `Kazo.Jarvis.Mobile.UI` | `Mobile/Link` (`IPcLink`, `SignalRPcLink`, `PcLinkOptions`), `Mobile/Home` (`PhoneHome`), `Mobile/Texts` (`DeviceLanguage`) |
| `Kazo.Jarvis.Mobile.Server` | `PhoneLinkHub`, `PhoneLinkBroadcast`, `AddJarvisPhoneLinkServer`, `MapJarvisPhoneLink` |
| `Kazo.Jarvis.Mobile` | Hôte MAUI Blazor Hybrid pour Android : une `BlazorWebView` qui montre `PhoneHome` |
| `Kazo.Jarvis.Features` | Tranche `Mobile/Link` : `PhoneLinkDesk` |
| `Kazo.Jarvis.Kernel` | `PhoneLink/PhoneLinkContract` (chemin, méthodes, `PhoneOrbState`, `PhoneExchange`, `PhoneSnapshot`), `PhoneLink/IPairedPhones`, message `TurnAnswered` |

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
cette page joint le hub du même hôte avec le jeton du téléphone simulé (`SimulatedPairedPhones`) : le lien réel est
donc testé. Pour la voir : `dotnet run --project src/Kazo.Jarvis.Web`, puis http://localhost:5180/mobile dans un
navigateur réduit à la taille d'un téléphone.

Tests Playwright : `MobileTests` (fenêtre de 412 × 915, tactile) : le téléphone joint le PC et montre l'orbe ; un
texte reçoit sa réponse écrite ; l'orbe du téléphone suit le PC et une demande parlée sur le PC apparaît sur le
téléphone. Tests unitaires : `PhoneLinkDeskTests`, et `PhoneDisplayComponentsTests` pour la règle de l'ADR 0028,
section 1 (composants d'affichage permis : `Orb`, `OrbLight`, `OrbHighQuality`).

## L'APK

`Kazo.Jarvis.Mobile` n'est pas dans `Kazo.Jarvis.slnx`. La tâche CI « Build the Android app » installe la charge de
travail `maui-android`, construit l'APK de débogage et le garde comme artefact `kazo-jarvis-android-debug`
(14 jours). Sur le PC : `dotnet workload install maui-android`, puis
`dotnet build src/Kazo.Jarvis.Mobile -c Debug`, ou Visual Studio avec la charge de travail MAUI.

Pour essayer l'APK sans jumelage : lancer l'hôte Web de test sur le PC, puis l'application dans l'émulateur
Android, qui joint le PC à l'adresse `10.0.2.2`.

## Choix provisoires de ce chantier

1. Adresse et jeton du PC lus dans les préférences Android (`pc.address`, `pc.token`), par défaut
   `http://10.0.2.2:5180` et le jeton du téléphone simulé, en attendant le jumelage par code QR (US4.2).
2. HTTP en clair permis sur Android (`usesCleartextTraffic`) en attendant HTTPS au jumelage.
3. Identité de l'application : `ca.kazo.jarvis`, titre « Jarvis », icône provisoire.
4. Orbe du téléphone en version légère, immobile au repos (batterie).
5. Textes du téléphone dans la langue de l'appareil (français, sinon anglais) ; dans l'hôte Web, la langue du PC
   simulé.
6. Le PC garde les 20 derniers échanges pour un téléphone qui se connecte ; l'historique stocké viendra plus tard.
7. Nouvel essai toutes les 3 secondes, sans fin, quand le PC ne répond pas ; le texte en cours reste dans le champ.
8. Une demande en attente compte pour une décision sur l'orbe du téléphone.
9. Le serveur du PC ouvert au réseau local (second écouteur Kestrel, fermé par défaut) n'est **pas encore** dans
   l'hôte Windows : il vient avec le jumelage.

## Vérifications sur un vrai téléphone

Rien n'a tourné sur Android : le conteneur de l'agent n'a pas le SDK Android. À vérifier avec Benoit : l'APK de la
CI s'installe, l'application démarre, l'orbe s'affiche et s'anime, le lien joint l'hôte Web de test depuis
l'émulateur.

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
| `Features` | `Mobile/Link/PhoneVoiceDesk` (micro et sortie de chaque téléphone, `IDeviceAudio`), `Conversation/Dialogue/CallDesk` ; `UtteranceListener` lit le micro de l'appareil du tour ou l'enregistrement ; `SpeechPlayer` joue sur la sortie de l'appareil du tour |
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
