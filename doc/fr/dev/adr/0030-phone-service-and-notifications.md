# ADR 0030 : le service maintenu du téléphone et ses notifications (complète 0009, 0023, 0024 et 0028)

## Statut

**Accepté** par Benoit le 2026-12-02 (« a », tel quel). Proposé le même jour (chantier `stage4/adr-0030-phone-notifications`), d'après les réponses de Benoit du même jour
aux quatre questions du chantier. Les points marqués « provisoire » sont des choix d'application qu'il peut changer.

- **Source :** réponses de Benoit du 2026-12-02 : « 1. A » (les demandes d'interaction et les annonces), « 2. B »
  (le téléphone notifie seulement après 5 minutes sans activité au PC), « 3. a » (le service démarre au lancement de
  l'appli et reste jusqu'à « Quitter »), « 4. A » (tout s'approuve depuis la notification, sauf la domotique de
  sécurité, qui ouvre l'appli). Récits US4.7 et US4.8 du
  [document de conception](../plans/design.md#étape-4--application-mobile-android).
- **Complète :** [ADR 0009](0009-permission-and-confirmation-model.md) (un canal d'accord de plus, le téléphone jumelé) ;
  [ADR 0023](0023-confirmation-request-in-a-turn.md) (la demande ouverte part aussi au téléphone) ;
  [ADR 0024](0024-announcement-turn.md) (l'annonce part aussi au téléphone) ;
  [ADR 0028](0028-android-app-and-mobile-web-version.md), section 3 (le lien vit dans le service, plus dans l'écran).
- **Ne décide pas :** l'écoute permanente (US4.9, essai E10) ; Jarvis qui fait sonner le téléphone (US5.3) ; les
  heures de silence du téléphone (US5.4) ; les notifications d'un téléphone qui ne joint pas le PC (aucun service
  externe de notification).

## Contexte

Le lien du téléphone vit aujourd'hui dans l'écran : quand l'appli passe en arrière-plan ou que l'écran s'éteint,
Android finit par couper la connexion, et le téléphone ne reçoit plus rien. Le PC, lui, a des choses à dire quand
l'utilisateur est loin : une demande d'accord (ADR 0023) qui attend sans délai, une session Claude Code qui finit
(ADR 0024). Aucun service externe de notification n'est permis (ADR 0028) : le téléphone ne reçoit que par son
propre lien.

## Décision

### 1. Le service maintenu

- Sur Android, un **service au premier plan** garde le lien avec le PC jumelé. Il démarre **au lancement de l'appli**
  et reste jusqu'à **« Quitter »** dans sa notification permanente, qui ferme le lien et l'appli.
- La notification permanente dit l'état du lien : « Connecté à <PC> », « PC injoignable, nouvel essai… » ou
  « Non jumelé ». La toucher ouvre l'appli.
- Le lien (`SignalRPcLink`) appartient au service dans l'hôte MAUI : l'écran s'y attache et s'en détache, il ne le
  ferme plus. Dans l'hôte Web et le navigateur, rien ne change (un lien par page).
- **Provisoire :** type de service `specialUse` (lien vers le PC de l'utilisateur), et `microphone` pendant un appel
  ou un enregistrement, pour que le micro reste ouvert écran éteint.
- **Provisoire :** le service redémarre après le redémarrage du téléphone seulement si l'appli a été ouverte depuis
  (pas de démarrage au boot).

### 2. Ce qui est notifié

- Deux genres de notification, dans deux canaux Android que l'utilisateur peut régler à part :
  - **Demande d'interaction** : la demande d'accord ouverte (ADR 0023), avec son résumé et qui la demande.
  - **Annonce** : ce que l'ADR 0024 fait dire au PC (fin de session Claude Code, tâche terminée, attente d'une
    permission).
- Les réponses de Jarvis ne sont pas notifiées.
- Une demande fermée sur le PC (accordée, refusée, interrompue) retire la notification sur tous les téléphones.

### 3. Quand le téléphone notifie

- Le téléphone notifie seulement quand **le PC n'a vu aucune activité depuis 5 minutes** (réponse de Benoit) :
  clavier, souris, ou un tour de Jarvis commencé au PC.
- Une demande ou une annonce arrivée pendant que le PC est actif est envoyée au téléphone dès que le délai est
  atteint, si elle est encore ouverte (une annonce : si elle a moins de 30 minutes, provisoire).
- Tous les téléphones jumelés et joints reçoivent la notification.
- **Provisoire :** le délai de 5 minutes se règle dans les paramètres du PC (section « Téléphones »).
- Un tour commencé au téléphone ne compte pas comme activité au PC.

### 4. Répondre depuis la notification

- **Demande d'interaction** de classe « Sensible » : boutons **« Approuver »** et **« Refuser »** dans la
  notification. La réponse part au PC par le lien ; le journal la garde avec le canal `phone` et le nom du téléphone.
- Classe **« Critique »** (domotique de sécurité, ADR 0009) : pas de bouton d'accord dans la notification. La
  toucher ouvre l'appli sur la demande, avec **« Approuver »** et **« Refuser »** ; l'accord dans l'appli ouverte est
  un canal fort, comme le clic sur le PC (le téléphone est jumelé, son jeton est propre à lui).
- **Annonce** : un bouton **« Ouvrir la conversation »**.
- Un accord qui arrive pour une demande déjà fermée est ignoré, comme un clic tardif sur le PC.
- **Provisoire :** l'écran verrouillé n'empêche pas « Refuser », mais « Approuver » demande de déverrouiller le
  téléphone (`setAuthenticationRequired`).

### 5. Le noyau et le lien

- Nouveau contrat `IUserActivity` (`Kernel/Desktop`) : le temps depuis la dernière activité au PC. L'hôte Windows le
  lit de Windows (`GetLastInputInfo`) ; l'hôte Web le simule.
- La tranche `Mobile/Link` gagne un bureau des notifications : il suit `IOpenConfirmations` et `AnnouncementToSay`,
  attend l'inactivité, et envoie aux téléphones.
- `IOpenConfirmations` accepte une réponse du téléphone : nouveau canal `ConfirmationChannels.Phone`.

Messages ajoutés au hub (`PhoneLinkContract`) :

| Sens | Message | Rôle |
| --- | --- | --- |
| PC → téléphones | `Notify(notice)` | Une demande ou une annonce à notifier : identifiant, genre, titre, texte, classe. |
| PC → téléphones | `Withdraw(id)` | La demande est fermée : la notification est retirée. |
| Téléphone → PC | `AnswerConfirmation(id, approved)` | « Approuver » ou « Refuser ». Rend `false` si la demande n'est plus ouverte. |

L'instantané du lien (`PhoneSnapshot`) porte aussi la demande ouverte, pour l'écran de l'appli.

### 6. Contrats natifs du téléphone

| Contrat | Android | Navigateur | Simulé |
| --- | --- | --- | --- |
| `IPhoneNotifications` | `NotificationManager`, deux canaux, actions par `BroadcastReceiver` ; permission `POST_NOTIFICATIONS` demandée au premier lancement (Android 13+) | Indisponible : la page montre la demande dans l'écran | Garde les notifications en mémoire, pour les tests |
| `IPhoneLinkService` | Service au premier plan qui garde le lien | Sans objet : le lien vit avec la page | Sans objet |

Notification refusée par l'utilisateur (permission, canal coupé) : l'écran le dit dans les paramètres, et la
demande reste visible dans l'appli ouverte.

## Conséquences

- Le téléphone reçoit les demandes et les annonces écran éteint, sans service externe, tant qu'il joint le PC.
- Une batterie un peu plus sollicitée par la connexion maintenue ; à mesurer pendant les essais.
- La domotique de sécurité gagne un canal d'accord, l'appli ouverte sur un téléphone jumelé ; la voix reste
  insuffisante.
- Rien de cela n'a tourné sur un vrai téléphone : la vérification (service tué par Android, écran éteint, réseau
  perdu puis retrouvé) se fait avec Benoit.
