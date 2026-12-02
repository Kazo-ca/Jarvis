# ADR 0029 : la voix sur le téléphone (complète 0005 et 0028)

## Statut

Proposé le 2026-12-02 (chantier `stage4/adr-0029-phone-voice`). Quatre questions posées à Benoit le même jour ;
l'ADR est écrit sur les recommandations (sections 1, 4, 3 et 6) en attendant ses réponses. Les points marqués
« provisoire » sont des choix d'application qu'il peut changer.

- **Source :** réponse de Benoit du 2026-12-02 (« A & B en parallèle ») : le chantier de la voix du téléphone
  avance en même temps que celui du jumelage. Récits US4.5 et US4.10 du
  [document de conception](../plans/design.md#étape-4--application-mobile-android).
- **Complète :** [ADR 0005](0005-assistant-state-machine-and-orb-contract.md) (une source d'activation de plus,
  et le tour sait d'où vient la voix) ; [ADR 0028](0028-android-app-and-mobile-web-version.md), section 3, qui
  laissait au chantier de la voix le format de la voix rendue au téléphone, et section 5 (premiers contrats natifs).
- **Ne décide pas :** l'écoute permanente sur le téléphone (US4.9, attend l'essai E10) ; le mot d'éveil sur le
  téléphone ; la compression de l'audio hors du réseau local (US4.11) ; les appels de l'étape 5.

## Contexte

Le téléphone est un satellite (ADR 0028) : il capte la voix et joue la réponse, mais la transcription, le modèle
et la synthèse restent sur le PC. Sur le PC, un tour parlé passe par trois tranches qui ne savent rien du
téléphone : `Voice/Transcription` lit le micro du PC (`IMicrophoneSource`), `Conversation` répond,
`Voice/Speech` joue la voix sur la sortie du PC (`IAudioPlayback`). La machine à états (ADR 0005) décide seule
quand un tour commence, s'annule ou s'interrompt.

Le but est de faire passer un tour venu du téléphone par ce même chemin, sans copier la détection de fin de
phrase ni la file de la voix, et sans que la voix sorte du mauvais appareil (US4.10).

## Décision

### 1. Le geste : toucher l'orbe

- Toucher l'orbe du téléphone fait ce que fait le clic gauche sur l'orbe du PC (ADR 0027, section 1) : au repos,
  Jarvis écoute le téléphone ; pendant l'écoute, l'écoute s'annule ; pendant que Jarvis réfléchit ou parle, il
  s'interrompt et écoute le téléphone (US1.12).
- La fin de la phrase est trouvée par le PC, avec le même détecteur que pour son propre micro (Silero, sinon le
  seuil d'énergie, ADR 0006). Le téléphone ne décide rien : il envoie le son tant que le PC écoute.
- Un texte écrit sur le téléphone reste un tour écrit (US4.6) : réponse écrite seulement, comme sur le PC.

### 2. Le noyau : une activation et un tour qui savent d'où vient la voix

- Nouvelle source `ActivationSource.Phone`. `ActivationRequested` et `TurnStarted` gagnent une propriété
  `Device` : le nom de l'appareil jumelé qui écoute et qui parle (`IPairedPhones`), `null` pour le PC.
- La table des transitions de l'ADR 0005 ne change pas pour les autres sources. `Phone` se comporte comme
  `Click`, à une différence près (section 3).
- Nouveau contrat du noyau `IDeviceAudio` (`Kernel/Audio`) : le micro et la sortie d'un appareil par son nom,
  `null` quand il n'est pas joint. La tranche du lien (`Features/Mobile/Link`) le met en œuvre ; les tranches de
  la voix le reçoivent sans connaître le téléphone (ADR 0002 : elles se parlent par le noyau).
  - `Voice/Transcription` lit `IDeviceAudio.MicrophoneOf(device)` quand le tour a un appareil, sinon le micro du
    PC. Même détecteur, même pré-écoute, même Whisper, même garde contre un micro muet (3 s sans son : fin de
    l'écoute).
  - `Voice/Speech` joue la voix du tour sur `IDeviceAudio.PlaybackOf(device)` quand le tour a un appareil.

### 3. Le micro coupé du PC ne bloque pas le téléphone

- La coupure du micro (US1.13) et la panne « micro absent » visent le micro du PC. Une activation venue du
  téléphone n'est pas refusée pour elles.
- Couper le micro du PC pendant l'écoute d'un tour venu du téléphone ne l'annule pas.

### 4. Seul l'appareil qui a écouté parle (US4.10)

- La voix d'un tour venu du téléphone ne joue que sur ce téléphone. Le PC reste muet et montre l'état (orbe,
  conversation) ; les autres téléphones aussi.
- La voix d'un tour venu du PC ne joue que sur le PC. Les téléphones montrent l'état en silence.
- **Provisoire :** si le téléphone n'est plus joint pendant la réponse, la voix est perdue, pas rejouée sur le
  PC ; la réponse écrite l'attend dans le fil quand il revient.

### 5. Le lien : un flux montant, une voix descendante

Messages ajoutés au hub (`PhoneLinkContract`) :

| Sens | Message | Rôle |
| --- | --- | --- |
| Téléphone → PC | `Activate` | L'orbe est touchée : le PC publie `ActivationRequested(Phone)` avec le nom du téléphone. |
| PC → ce téléphone | `ListenNow(turn)` | La machine à états a ouvert un tour qui écoute ce téléphone : il ouvre son micro. |
| Téléphone → PC | `StreamUtterance(turn, flux)` | Flux SignalR d'un tour : PCM 16 bits signé, 16 kHz, mono, par blocs d'environ 100 ms. |
| PC → ce téléphone | `StopListening(turn)` | L'écoute est finie (fin de phrase, rien entendu, annulée) : il ferme son micro. |
| PC → ce téléphone | `PlayVoice(clip)` | Une phrase à jouer ; la réponse du téléphone arrive quand elle est jouée (résultat client de SignalR). |
| PC → ce téléphone | `StopVoice` | Arrêt net (US1.12) : le son s'arrête et la file se vide. |

- Le téléphone n'ouvre son micro que sur `ListenNow` : la machine à états reste seule juge (un toucher pendant
  l'écoute annule, il n'ouvre rien).
- Le PC n'accepte un flux que du téléphone dont c'est le tour, et seulement pendant l'écoute de ce tour.
- `PlayVoice` attend que le téléphone ait joué la phrase : la file de la voix (une phrase synthétisée d'avance,
  ADR 0006) et le passage à « repos » après la dernière phrase restent ceux du PC.

### 6. Le format de la voix : PCM

- La voix part en PCM 16 bits signé, mono, à la fréquence du moteur (22 050 Hz pour Piper, 24 000 pour Kokoro),
  phrase par phrase. Environ 45 Ko par seconde : sans souci sur le réseau local.
- La compression (Opus ou autre) se décide avec l'usage hors de la maison (US4.11).

### 7. Les contrats natifs du téléphone

Deux contrats dans `Mobile.UI` (`Mobile/Native/`), selon l'ADR 0028, section 5 :

| Contrat | Android (`Kazo.Jarvis.Mobile`) | Navigateur (`Mobile.UI`, JavaScript) | Simulé (`Kazo.Jarvis.Web`) |
| --- | --- | --- | --- |
| `IPhoneMicrophone` | `AudioRecord`, 16 kHz mono, permission `RECORD_AUDIO` demandée au premier toucher | `getUserMedia` et `AudioWorklet`, ramené à 16 kHz | Un son fixe ; la fin de phrase vient du détecteur simulé |
| `IPhoneSpeaker` | `AudioTrack` | Web Audio (`AudioContext`) | Note ce qui est « joué », pour les tests |

- Chaque contrat dit s'il est disponible et pourquoi pas. Micro indisponible (permission refusée, navigateur
  sans `getUserMedia`, page en HTTP hors `localhost`) : l'orbe reste visible, le toucher est grisé et la raison
  s'affiche sous l'orbe.
- **Provisoire :** dans l'hôte Web, la page `/mobile` prend la mise en œuvre simulée (Playwright) ;
  `/mobile?native=browser` prend celle du navigateur, pour un essai à la main.

## Conséquences

- Un tour du téléphone passe par la même transcription, la même conversation et la même file de voix que le PC :
  aucune règle copiée.
- La table des transitions grandit d'une source ; les messages `ActivationRequested` et `TurnStarted` d'une
  propriété, `null` partout ailleurs.
- La voix part non compressée : à revoir avant l'usage par VPN.
- Rien de cela n'a tourné sur un vrai téléphone : la vérification (micro, haut-parleur, délai) se fait avec Benoit.
