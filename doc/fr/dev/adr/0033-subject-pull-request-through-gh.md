# ADR 0033 : la PR d'un sujet, lue par GitHub CLI

## Statut

Accepté par Benoit le 2026-12-07 (chantier `stage2/46-subject-pull-request-adr`), d'après sa réponse « 1. a »
à la question « Comment Jarvis trouve-t-il la PR d'un sujet ? ». Les points marqués « provisoire » sont des
choix d'application qu'il peut changer.

- **Source :** fil « Terminer la vue projets », 7 décembre 2026 ; réponse A : « Par `gh` (GitHub CLI) s'il est
  installé sur ton PC : Jarvis se sert de ta connexion existante et ne garde aucun jeton ».
- **Complète :** [ADR 0026](0026-projects-subjects-and-their-threads.md) (la vue des projets) et
  [ADR 0031](0031-projects-window-and-orb-slot.md) (son habillage, maquette 3 : « PR 62 » à côté d'un sujet).
- **Ne décide pas :** l'ouverture de la PR dans un navigateur (l'ADR 0022 interdit de piloter le navigateur de
  l'utilisateur) ; les issues et les vérifications d'une PR.

## Contexte

La maquette 3 montre la PR d'un sujet (« PR 62 ») dans le panneau du projet. Le dépôt et la branche d'un sujet
sont déjà connus : le registre des sessions Claude Code lit `origin` et la branche dans le dossier `.git`, sans
lancer Git (chantier 44). La PR, elle, n'existe que sur GitHub. Trois voies : GitHub CLI (`gh`), l'API REST avec
un jeton gardé par Jarvis, ou pas de PR.

## Décision

### 1. GitHub CLI, avec la connexion de l'utilisateur

- Jarvis demande la PR d'une branche à `gh`, s'il est installé et connecté : `gh pr list --repo
  <propriétaire>/<nom> --head <branche> --state all --json number,title,state,url --limit 1`.
- Jarvis **ne garde aucun jeton** et ne lit pas celui de `gh` : il lance le programme, qui se sert de la
  connexion que l'utilisateur a faite lui-même (`gh auth login`).
- Seuls les dépôts de `github.com` sont demandés. Un sujet sans branche (branche principale, dossier hors de
  Git) n'a pas de PR.

### 2. Sans `gh`, rien ne change

- `gh` absent, pas connecté, ou qui ne répond pas : la vue ne montre pas de PR, sans message d'erreur. Le
  journal de Jarvis le note une fois.

### 3. Un contrat du noyau

- Le noyau porte le contrat (`IPullRequests`) ; la mise en œuvre qui lance `gh` est un adaptateur de l'hôte
  Windows ; l'hôte Web a une mise en œuvre simulée pour les tests. La tranche `Projects/View` ne lance aucun
  programme.

### 4. Ce que la vue montre

- Dans le panneau, à droite d'un sujet : « PR 62 » (à la place de la branche, que le centre dit déjà).
- Dans le centre, sous le titre du sujet : « PR 62 » et son état (ouverte, fusionnée, fermée), à côté de la
  branche.

### Choix provisoires

1. Une réponse est gardée 5 minutes par dépôt et branche ; un échec aussi, pour ne pas relancer `gh` à chaque
   affichage.
2. `gh` a 10 secondes pour répondre.
3. La PR la plus récente de la branche est montrée, qu'elle soit ouverte, fusionnée ou fermée.
4. « PR 62 » est un texte, pas un lien.

## Conséquences

- Une connexion sortante de plus : `gh` vers `api.github.com`, seulement quand la vue montre un sujet d'un
  dépôt GitHub. Elle entre dans la liste des connexions sortantes de la recette.
- Rien à régler dans Jarvis : installer et connecter `gh` suffit.
