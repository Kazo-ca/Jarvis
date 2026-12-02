# ADR 0028 : l'application Android, sa version web et le pont vers les fonctions natives

## Statut

Accepté par Benoit le 2026-11-30 (chantier `stage4/adr-0028-android-app`) : sa réponse « je suis d'accord avec
tes recommandations » aux six questions posées le même jour prend les sections 1 à 7 telles qu'écrites. Les
points marqués « provisoire » sont des choix d'application qu'il peut changer.

- **Source :** message de Benoit du 2026-11-30 : « Commencer le projet android. On doit s'assurer de
  réutiliser les components Blazor quand on le peut. Si une version mobile est nécessaire, faire une autre
  `RazorClassLibrary`. J'aimerais qu'on ait une version web pour nous permettre de faire des tests e2e
  (playwright) sur le ui et que tu puisses voir l'interface sans dépendre d'un émulateur android ou d'un
  téléphone physique. Il est sûr que certaines fonctions ne marcheront pas dans la version web… Prendre en
  compte que nous devrons probablement avoir une sorte de proxy […] pour faire passer une commande de blazor
  ou javascript […]. Nous allons peut-être vouloir avoir une version mobile, web hébergée sur l'ordinateur du
  client dans la v2, avec les limitations acceptées. »
- **Complète :** [ADR 0003](0003-hosts-and-native-services.md), section 4 (« Hôte mobile »), qui renvoyait
  les services natifs et le transport du téléphone à un ADR de l'étape 4 ; [ADR 0002](0002-vertical-slices-kernel-and-dependency-rules.md)
  pour une exception à la règle « une tranche n'en référence pas une autre » (section 1).
- **Ne décide pas :** l'écoute permanente sur le téléphone (US4.9, attend l'essai E10) ; les appels de
  l'étape 5 ; le rendu (Blazor Server ou WebAssembly) de la version web servie par le PC en v2 ; le dessin
  des écrans du téléphone (maquettes à faire avant chaque chantier d'écran).

## Contexte

Le téléphone est un **satellite** du PC (document de conception, étape 4) : le modèle, la mémoire, les outils
et les sessions Claude restent sur le PC. Le téléphone montre l'orbe, capte la voix, joue la réponse, écrit,
reçoit les notifications et répond aux demandes de permission.

Les tranches de `Kazo.Jarvis.Features` sont faites pour le PC : leurs vues injectent les services du PC
(`IMessageBus`, `ITaskBoard`, réglages…). Plusieurs composants sont déjà séparés en un composant
d'affichage, qui ne prend que des paramètres (`Orb`), et une vue branchée sur ces services (`OrbView`).

Benoit veut aussi une version web de l'interface du téléphone : pour Playwright et pour que l'agent voie
l'interface sans émulateur, puis, probablement en v2, comme fonctionnalité servie par le PC au navigateur du
téléphone.

## Décision

### 1. Trois projets

| Projet | Genre | Contenu |
| --- | --- | --- |
| `Kazo.Jarvis.Mobile.UI` | Bibliothèque Razor (RCL) | Les tranches du téléphone, rangées comme celles de `Features` : `Mobile/<Domaine>/<Tranche>/`. Aucune dépendance de plateforme. |
| `Kazo.Jarvis.Mobile` | Hôte MAUI Blazor Hybrid, Android | Démarrage, `BlazorWebView`, mises en œuvre Android des contrats natifs, service Android maintenu. |
| `Kazo.Jarvis.Web` (existant) | Hôte Web de test | Sert aussi les pages du téléphone sous `/mobile` (section 4). |

- `Mobile.UI` référence `Kernel` et `Features`. Elle ne référence jamais `Adapters` ni un hôte.
- **Exception à l'ADR 0002 :** une tranche de `Mobile.UI` peut utiliser un **composant d'affichage** de
  `Features` : un composant qui n'injecte aucun service du PC, seulement des paramètres, des textes
  (`IStringLocalizer`) et `IJSRuntime`. Un test d'architecture liste ces composants permis. Les vues
  branchées (`OrbView`, `ConversationWindow`…) ne sont jamais utilisées par le téléphone.
- Quand un composant utile au téléphone mélange affichage et services, on le sépare en deux dans `Features`
  (comme `Orb` et `OrbView`), dans le chantier qui en a besoin.
- **Plus tard, si le poids gêne** (le téléphone embarque tout `Features`), les composants d'affichage
  déménagent dans une RCL commune `Kazo.Jarvis.UI`. Ce n'est pas fait maintenant.

### 2. Un seul contrat vers le PC : `IPcLink`

- Les tranches du téléphone ne parlent au PC que par `IPcLink`, défini dans `Mobile.UI` (pas dans le noyau :
  le PC ne l'utilise pas). Il donne :
  - l'état de l'assistant et le niveau sonore en temps réel (pour l'orbe) ;
  - l'envoi d'un texte et le fil de la conversation ;
  - l'envoi d'un énoncé capté par le téléphone et la réception de la voix à jouer ;
  - les demandes en attente (permission, confirmation) et la réponse à l'une d'elles ;
  - l'état du lien (connecté, en reconnexion, PC injoignable, US4.12).
- Mises en œuvre : `SignalRPcLink` (le vrai, section 3), dans `Mobile.UI` puisqu'il ne dépend d'aucune
  plateforme ; une mise en œuvre simulée pour les tests unitaires.
- Le contrat grandit par chantier, quand une tranche en a besoin (ADR 0003, section 5).

### 3. Transport : SignalR sur un serveur du PC ouvert au réseau local

- Le PC expose un **hub SignalR** (WebSocket, repli automatique) sur un **second écouteur** Kestrel, distinct
  du serveur local des hooks (ADR 0021, qui reste sur `127.0.0.1`).
- Ce second écouteur est **fermé par défaut** (US4.1). Ouvert, il écoute sur le réseau local et l'adresse du
  VPN, jamais sur Internet, et reste **hors du tunnel Relais** (ADR 0013).
- **Jeton par appareil** reçu au jumelage par code QR (US4.2), gardé dans le coffre du PC et dans le stockage
  sécurisé du téléphone. Aucune méthode du hub ne répond sans jeton valide. Révocation en un clic (US4.3).
- Le hub est une tranche de `Features` (`Features/Mobile/Link/`), branchée sur les messages du noyau comme
  les autres tranches. Les hôtes Windows et Web la montent ; elle traduit les messages du noyau en messages
  du hub et inversement, sans logique propre.
- L'audio voyage en flux SignalR (PCM 16 kHz mono pour l'énoncé ; format de la voix à fixer par le chantier
  de la voix, provisoire : PCM).
- **Provisoire :** le chiffrement (HTTPS avec un certificat propre au PC, empreinte reçue au jumelage) est fixé
  par le chantier du jumelage. Avant lui, le lien ne tourne que dans l'hôte de test.

### 4. La version web : d'abord pour les tests, puis une fonctionnalité de la v2

- L'hôte Web de test sert les pages de `Mobile.UI` sous `/mobile`. Elles parlent au Jarvis simulé de ce même
  hôte **par le vrai `SignalRPcLink`** et le vrai hub : Playwright teste ainsi le téléphone, le lien et le
  PC d'un bout à l'autre, dans une fenêtre à la taille d'un téléphone.
- Les fonctions natives y prennent leur mise en œuvre navigateur ou simulée (section 5).
- **En v2 (non construit) :** l'hôte Windows pourra servir ces mêmes pages au navigateur du téléphone, avec
  les limites acceptées (pas de service maintenu, pas de notification quand la page est fermée, micro
  seulement en HTTPS). Rien dans `Mobile.UI` ne doit supposer l'hôte MAUI : c'est la règle qui garde cette
  porte ouverte. Le choix entre Blazor Server et WebAssembly se fera alors.

### 5. Le pont vers les fonctions natives

- Dans Blazor Hybrid, les composants tournent en .NET sur le téléphone. Le « pont » est donc **un contrat C#
  par fonction native**, injecté, et non une commande texte passée par JavaScript comme avec Xamarin.
- Chaque contrat vit dans `Mobile.UI` (`Mobile/Native/`) et a trois mises en œuvre :

| Mise en œuvre | Où | Comment |
| --- | --- | --- |
| Android | `Kazo.Jarvis.Mobile` | API Android et MAUI |
| Navigateur | `Mobile.UI` | Module JavaScript (`*.razor.js` ou `wwwroot`) appelé par `IJSRuntime` : `getUserMedia`, Web Audio, API Notification |
| Simulée | `Kazo.Jarvis.Web` | Déterministe, pilotée par les tests |

- Chaque contrat dit s'il est disponible (`IsAvailable`, et la raison quand il ne l'est pas). L'interface
  **grise** une fonction indisponible et dit pourquoi (« Non disponible dans la version web »), au lieu de
  la cacher ou d'échouer au clic.
- Contrats de départ, ajoutés quand une tranche en a besoin : capture du micro, lecture de la voix,
  notifications, service maintenu, stockage sécurisé du jeton, lecture du code QR.
- Un appel du JavaScript vers .NET (`DotNetObjectReference`) n'est permis que pour remonter un événement
  d'une API du navigateur (un tampon audio, un clic sur une notification).

### 6. Construction et tests

- `Kazo.Jarvis.Mobile` ne fait pas partie de la construction Linux principale : le SDK Android n'est pas
  disponible partout (le conteneur de l'agent ne peut pas le télécharger). Une tâche CI « Android » à part
  installe la charge de travail `maui-android`, construit l'APK de débogage et le garde comme artefact.
- `Mobile.UI` fait partie de la construction principale ; ses tests unitaires et ses tests Playwright
  (`/mobile`) tournent avec les autres.
- La vérification sur un vrai téléphone (micro, haut-parleur, service maintenu, batterie) se fait avec Benoit,
  comme les vérifications Windows.

### 7. Branche et premier chantier

- Série `stage4`, branche `stage4/base`. Elle part de `main` une fois `stage2/base` fusionnée dans `main`, par
  une PR que Benoit permet à l'agent de fusionner (réponse à la question 6).
- Premier chantier : les trois projets, l'hôte MAUI qui démarre et affiche l'orbe, les pages `/mobile` avec
  l'orbe nourrie par le lien et l'envoi d'un texte au PC, le test d'architecture de la section 1, la tâche CI
  Android.

## Conséquences

- Le téléphone réutilise les composants d'affichage sans embarquer les vues du PC ; chaque composant mixte
  utile au téléphone sera séparé en deux.
- Le PC n'expose au téléphone qu'un hub de taille limitée, au lieu de ses services du noyau.
- La version web existe dès le premier chantier, sans émulateur ; ce que le navigateur ne peut pas faire est
  visible comme tel, et la v2 hérite de cette règle.
- Trois mises en œuvre par contrat natif du téléphone à tenir à jour.
- L'APK ne se construit pas dans le conteneur de l'agent : il faut la CI ou le PC de Benoit.
