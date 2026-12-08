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

### Pas encore fait

Le téléphone ne réagit pas encore à `Ring` (chantier 3) ; Jarvis n'expose pas encore la demande à l'appel accepté
(chantier 4).
