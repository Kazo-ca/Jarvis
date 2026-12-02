# ADR 0029 : la voix sur le téléphone, enregistrée ou en appel direct (complète 0005, 0025 et 0028)

## Statut

**Accepté** par Benoit le 2026-12-02 (« a », tel quel). Proposé le même jour (chantier `stage4/adr-0029-phone-voice`), d'après les réponses de Benoit du même jour aux
quatre questions du chantier et à deux précisions (format de l'enregistrement, section 3 ; mode appel, section 4).
Les points marqués « provisoire » sont des choix d'application qu'il peut changer.

- **Source :** réponses de Benoit du 2026-12-02 aux quatre questions du chantier : « Si on est pas en mode appel,
  on appuie ; ça commence à enregistrer. Ensuite on a un bouton `envoyer` et un bouton `annuler` et ça envoie le
  fichier mp3 au serveur. Pour le reste je suis d'accord avec tes recommandations. N'oublie pas le mode `Appel en
  direct`. » Puis, aux précisions : « 1. A » (WAV) et « Une icône `Téléphone` nous fait passer dans un mode d'appel.
  Avec les mêmes options que l'application native du téléphone (haut-parleur, combiné & Bluetooth). Il est
  important ici d'utiliser le mode de communication télécommunication pour être compatible Android Auto et autres
  périphériques de communication. On doit pouvoir le choisir dans les paramètres de l'application dans la section
  source audio. » Récits US4.5 et US4.10 ; cœur d'US5.1 et US5.2 du
  [document de conception](../plans/design.md#étape-4--application-mobile-android).
- **Complète :** [ADR 0005](0005-assistant-state-machine-and-orb-contract.md) (deux entrées et une source
  d'activation de plus, le tour sait d'où vient la voix) ; [ADR 0025](0025-task-agents-and-their-memories.md),
  section 12 (le mode « Appel » lancé depuis le téléphone) ; [ADR 0028](0028-android-app-and-mobile-web-version.md),
  section 3 (format de la voix rendue au téléphone) et section 5 (premiers contrats natifs).
- **Ne décide pas :** l'écoute permanente (US4.9, attend l'essai E10) ; le mot d'éveil sur le téléphone ; ce
  qui reste de l'étape 5 : Jarvis qui appelle le téléphone (US5.3 à US5.5), le NIP pendant un appel (US5.6), le
  journal des appels (US5.8), écran éteint (US5.2) ; l'affichage de l'appel sur l'écran d'Android Auto (section 4) ;
  la compression hors du réseau local (US4.11).

## Contexte

Le téléphone est un satellite (ADR 0028) : il capte la voix et joue la réponse, mais la transcription, le modèle
et la synthèse restent sur le PC. Sur le PC, un tour parlé passe par trois tranches qui ne savent rien du
téléphone : `Voice/Transcription` lit le micro du PC (`IMicrophoneSource`) et trouve la fin de la phrase,
`Conversation` répond, `Voice/Speech` joue la voix sur la sortie du PC (`IAudioPlayback`). La machine à états
(ADR 0005) décide seule quand un tour commence, s'annule ou s'interrompt.

Benoit veut deux façons de parler depuis le téléphone : un message enregistré, envoyé quand il le décide ; et un
appel en direct, où la conversation continue sans toucher l'écran à chaque phrase.

## Décision

### 1. Hors appel : enregistrer, puis « Envoyer » ou « Annuler »

- Toucher l'orbe du téléphone lance l'enregistrement **sur le téléphone**. Le PC n'en sait rien tant que rien
  n'est envoyé : l'orbe du PC reste au repos.
- Pendant l'enregistrement, l'écran montre la durée et deux boutons : **« Envoyer »** et **« Annuler »**.
  « Annuler » jette l'enregistrement. « Envoyer » l'envoie au PC comme un fichier.
- Le PC le transcrit avec Whisper et répond comme à une demande parlée : la voix revient sur le téléphone
  (section 5) et l'échange s'ajoute au fil.
- Si Jarvis réfléchit ou parle quand l'orbe est touchée, il s'arrête (US1.12), puis l'enregistrement commence.
- Un envoi pendant que Jarvis est occupé est refusé, comme un texte (US4.6) : l'enregistrement reste sur le
  téléphone et « Envoyer » peut être touché de nouveau.
- **Provisoire :** l'enregistrement s'arrête seul après 60 secondes et attend « Envoyer » ou « Annuler ».

### 2. En appel : le micro suit la conversation

- L'appel en direct est le mode « Appel » de l'ADR 0025, section 12, lancé depuis le téléphone : l'agent garde la
  main d'un tour à l'autre et Jarvis écoute la suite sans qu'on touche l'écran, jusqu'à « au revoir ».
- Le micro du téléphone s'ouvre à chaque écoute et le son part **en direct** vers le PC, qui trouve la fin de la
  phrase avec le même détecteur que pour son propre micro (Silero, sinon le seuil d'énergie, ADR 0006).
- Le micro se ferme pendant que Jarvis réfléchit et parle, puis se rouvre pour la phrase suivante (sinon le
  téléphone s'entendrait lui-même).
- Pendant l'appel, toucher l'orbe fait ce que fait le clic gauche sur l'orbe du PC (ADR 0027, section 1) :
  pendant l'écoute, elle s'annule ; pendant que Jarvis réfléchit ou parle, il est coupé et écoute de nouveau.

### 3. Le format de l'enregistrement : WAV

- Un fichier **WAV** (réponse de Benoit), PCM 16 bits signé, 16 kHz, mono :
  environ 32 Ko par seconde, rien à encoder sur le téléphone ni à décoder sur le PC, le format de Whisper et de
  l'appel en direct.
- Ni Android ni les navigateurs n'ont d'encodeur MP3 intégré. Le MP3 demanderait un encodeur ajouté à
  l'application et à la page web, et un décodeur sur le PC. La compression se décide avec l'usage par VPN (US4.11).
- Le PC refuse un fichier qui n'est pas ce WAV, ou plus long que 2 minutes (provisoire).

### 4. Le mode appel

- Une icône **« Téléphone »** sur l'écran du téléphone fait passer en mode appel ; Jarvis écoute aussitôt. Un
  bouton **« Raccrocher »** le termine, comme « au revoir ».
- Pendant l'appel, l'écran donne les mêmes choix de sortie que l'application Téléphone d'Android :
  **haut-parleur**, **combiné** et **Bluetooth** (grisé quand aucun appareil Bluetooth n'est relié).
- Sur Android, l'appel utilise le **mode audio de télécommunication** (`MODE_IN_COMMUNICATION`, micro
  `VOICE_COMMUNICATION` avec l'annulation d'écho du téléphone, sortie `USAGE_VOICE_COMMUNICATION`) : le son passe
  par le combiné, le haut-parleur ou le Bluetooth comme un appel, ce qui le rend compatible avec la voiture et les
  autres périphériques de communication. Hors appel, le message enregistré et sa réponse restent en mode média.
- Les paramètres de l'application ont une section **« Source audio »** : le mode audio de l'appel
  (télécommunication par défaut, ou média) et la sortie de départ de l'appel (combiné par défaut, haut-parleur ou
  Bluetooth quand il est relié).
- **Provisoire :** l'affichage de Jarvis comme un appel sur l'écran d'Android Auto demande en plus de déclarer
  l'appel à Android (service d'appel autogéré, `ConnectionService`). Ce sera un chantier suivant, vérifié dans la
  voiture de Benoit.
- Un appel lancé depuis le téléphone écoute et parle sur ce téléphone, d'un tour à l'autre. Un appel lancé sur le
  PC (bouton « Appeler » de la fenêtre de conversation) reste sur le PC.
- Le téléphone montre si un appel est en cours (US5.7), qu'il vienne de lui ou du PC.
- **Provisoire :** Jarvis ne dit pas de salutation au décroché (US5.1) : il écoute tout de suite. La salutation
  viendra avec l'étape 5.

### 5. Seul l'appareil qui a écouté parle (US4.10)

- La voix d'un tour venu du téléphone, enregistré ou en appel, ne joue que sur ce téléphone. Le PC reste muet et
  montre l'état (orbe, conversation) ; les autres téléphones aussi.
- La voix d'un tour venu du PC ne joue que sur le PC. Les téléphones montrent l'état en silence.
- **Provisoire :** si le téléphone n'est plus joint pendant la réponse, la voix est perdue, pas rejouée sur le PC ;
  la réponse écrite l'attend dans le fil.
- La voix part en **PCM 16 bits** signé, mono, à la fréquence du moteur (22 050 Hz pour Piper, 24 000 pour
  Kokoro), phrase par phrase (réponse de Benoit à la question 4).

### 6. Le micro coupé du PC ne bloque pas le téléphone

- La coupure du micro (US1.13) et la panne « micro absent » visent le micro du PC. Un envoi ou une écoute venu
  du téléphone n'est pas refusé pour elles (réponse de Benoit à la question 3).
- Couper le micro du PC pendant une écoute du téléphone ne l'annule pas.

### 7. Le noyau

- `ActivationRequested` et `TurnStarted` gagnent une propriété `Device` : le nom de l'appareil jumelé qui écoute
  et qui parle (`IPairedPhones`), `null` pour le PC. Nouvelle source `ActivationSource.Phone` (un toucher pendant
  l'appel) ; les activations `Call` qui suivent un tour du téléphone portent son nom.
- Nouvelle entrée `RecordingSubmitted` (les échantillons et l'appareil) : au repos, elle ouvre un tour parlé dont
  `TurnStarted` porte l'enregistrement ; ignorée sinon. La transcription n'écoute alors aucun micro : elle publie
  `UtteranceEnded` et transcrit l'enregistrement.
- Nouvelle entrée `StopRequested` : pendant l'écoute, l'annule ; pendant que Jarvis réfléchit ou parle,
  l'interrompt (US1.12) sans ouvrir d'écoute ; ignorée au repos.
- Messages `CallStartRequested` (avec l'appareil), `CallEndRequested` et `CallStateChanged` (appel en cours, et
  sur quel appareil) : la tranche du lien demande, la tranche de la conversation tient le mode « Appel » et dit
  ce qu'il devient. Aucune tranche n'en référence une autre (ADR 0002).
- Nouveau contrat `IDeviceAudio` (`Kernel/Audio`) : le micro et la sortie d'un appareil par son nom, `null` quand
  il n'est pas joint. La tranche du lien le met en œuvre ; `Voice/Transcription` lit le micro de l'appareil du
  tour, `Voice/Speech` joue sur sa sortie.

### 8. Le lien

Messages ajoutés au hub (`PhoneLinkContract`) :

| Sens | Message | Rôle |
| --- | --- | --- |
| Téléphone → PC | `SubmitRecording(flux)` | Le fichier WAV, en blocs d'un flux SignalR. Rend `true` si le PC l'a pris. |
| Téléphone → PC | `Stop` | Arrête Jarvis (section 1). |
| Téléphone → PC | `StartCall`, `EndCall` | Lance ou termine l'appel en direct (section 4). |
| Téléphone → PC | `Activate` | Toucher l'orbe pendant l'appel (section 2). |
| PC → ce téléphone | `ListenNow(tour)` | Un tour écoute ce téléphone : il ouvre son micro et envoie `StreamUtterance`. |
| Téléphone → PC | `StreamUtterance(tour, flux)` | Le son en direct : PCM 16 bits signé, 16 kHz, mono, blocs d'environ 100 ms. Accepté seulement du téléphone dont c'est le tour, pendant son écoute. |
| PC → ce téléphone | `StopListening(tour)` | L'écoute est finie : il ferme son micro. |
| PC → ce téléphone | `PlayVoice(phrase)` | Une phrase à jouer ; la réponse du téléphone arrive quand elle est jouée (résultat client SignalR), si bien que la file de la voix du PC garde son rythme. |
| PC → ce téléphone | `StopVoice` | Arrêt net (US1.12). |
| PC → téléphones | `CallChanged` | L'appel commence ou finit. |

### 9. Les contrats natifs du téléphone

Deux contrats dans `Mobile.UI` (`Mobile/Native/`), selon l'ADR 0028, section 5 :

| Contrat | Android (`Kazo.Jarvis.Mobile`) | Navigateur (`Mobile.UI`, JavaScript) | Simulé (`Kazo.Jarvis.Web`) |
| --- | --- | --- | --- |
| `IPhoneMicrophone` | `AudioRecord`, 16 kHz mono, permission `RECORD_AUDIO` demandée au premier toucher | `getUserMedia` et Web Audio, ramené à 16 kHz | Un son fixe ; le détecteur simulé dit quand il « parle » |
| `IPhoneSpeaker` | `AudioTrack` | Web Audio (`AudioContext`) | Compte ce qui est « joué », pour les tests |
| `IPhoneCallAudio` | `AudioManager` : mode de télécommunication, choix de la sortie (`setCommunicationDevice`, sinon haut-parleur et Bluetooth SCO avant Android 12) | Indisponible : le navigateur ne choisit pas la sortie | Garde la sortie choisie, pour les tests |
| `IPhoneSettings` | Préférences Android | Mémoire de la page | Mémoire |

- Le même micro sert à l'enregistrement et à l'appel : il donne des blocs PCM 16 kHz ; le téléphone en fait un
  WAV ou les envoie en direct. En mode appel, l'Android ouvre le micro et la sortie en télécommunication.
- Chaque contrat dit s'il est disponible et pourquoi pas. Micro indisponible (permission refusée, navigateur sans
  `getUserMedia`, page en HTTP hors `localhost`) : l'orbe reste visible, le toucher et l'appel sont grisés et la
  raison s'affiche sous l'orbe.
- **Provisoire :** dans l'hôte Web, `/mobile` prend la mise en œuvre simulée (Playwright) ;
  `/mobile?native=browser` celle du navigateur, pour un essai à la main.

## Conséquences

- Un tour du téléphone passe par la même transcription, la même conversation et la même file de voix que le PC ;
  en appel, par la même détection de fin de phrase et le même mode « Appel ». Aucune règle copiée.
- La machine à états grandit de deux entrées et d'une source ; `ActivationRequested` et `TurnStarted` d'une
  propriété, `null` partout ailleurs.
- L'enregistrement et la voix partent non compressés : à revoir avant l'usage par VPN.
- Une partie d'US5.1, US5.2 et US5.7 est faite à l'étape 4 ; l'étape 5 garde le reste.
- Rien de cela n'a tourné sur un vrai téléphone : la vérification (micro, haut-parleur, délai, appel) se fait avec
  Benoit.
