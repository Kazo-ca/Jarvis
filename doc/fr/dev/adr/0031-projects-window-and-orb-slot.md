# ADR 0031 : la fenêtre de la vue des projets, sa barre d'état et la place de l'orbe

## Statut

Accepté par Benoit le 2026-12-01 (chantier `stage2/34-projects-view-look-adr`), d'après ses trois réponses.
Les points marqués « provisoire » sont des choix d'application qu'il peut changer.

- **Source :** message de Benoit du 2026-12-01 sur la capture de la vue : « ne ressemble pas beaucoup à la
  maquette … Il manque des trucs et du design … quand la fenêtre est ouverte, l'orbe de Jarvis a son
  emplacement dans l'écran », puis ses réponses : « l'orbe flottante est cachée ou fermée. Elle a un
  conteneur à l'intérieur de la fenêtre de projet. La fenêtre de projet est une vraie fenêtre (agrandir /
  restaurer, réduire et fermer) mais avec un style personnalisé » ; la barre d'état de la maquette, « mais
  la barre des tâches de Windows est visible » ; les sept chantiers du plan.
- **Complète :** [ADR 0026](0026-projects-subjects-and-their-threads.md), section 7 (la disposition), dont les
  maquettes restent la référence de l'habillage ; [ADR 0027](0027-orb-gestures.md) (les gestes valent aussi
  pour l'orbe montrée dans la vue).
- **Remplace :** le choix provisoire 1 du chantier 24 (« une fenêtre ordinaire, avec sa barre de titre ; pas
  la barre d'état de la maquette »).
- **Ne décide pas :** le comportement des fils, des tâches et des sujets (ADR 0026) ; la vue sur le téléphone.

## Contexte

La vue construite a les fonctions de l'ADR 0026 mais pas l'allure des maquettes : fenêtre Windows ordinaire
titrée « Projets », pas de barre d'état, panneaux sans cadre, et l'orbe reste dans sa fenêtre flottante, qui
recouvre un coin de la vue. Sur Windows, l'orbe et la vue sont deux fenêtres ; une tranche ne peut pas
appeler la tranche de l'orbe (ADR 0002).

## Décision

### 1. Une vraie fenêtre, au style de Jarvis

- La vue reste une fenêtre de Windows : elle est dans la barre des tâches et dans Alt+Tab, elle s'agrandit,
  se restaure, se réduit, se ferme, se redimensionne par ses bords et s'ancre (Win+flèches).
- Elle n'a plus le cadre ni la barre de titre de Windows. Sa barre d'état (section 2) sert de barre de
  titre : on déplace la fenêtre en la tirant, un double-clic l'agrandit ou la restaure, et elle porte à
  droite trois boutons au style de Jarvis : réduire, agrandir / restaurer, fermer.
- Elle s'ouvre agrandie. Agrandie, elle occupe la zone de travail de l'écran : **la barre des tâches de
  Windows reste visible**. Il n'y a pas de mode plein écran exclusif.
- Le noyau le demande par `DialogRequest` : une fenêtre « sans cadre du système », dont le composant dessine
  la barre. Un contrat du noyau donne au composant les trois commandes de sa fenêtre et son état (agrandie
  ou non). Les autres fenêtres de Jarvis (réglages, conversation) ne changent pas.
- **Provisoire :** Échap ne ferme pas la vue (on y écrit ; une touche ne doit pas la faire disparaître). Elle
  se ferme par son bouton, par Alt+F4 et par un double-clic sur l'orbe (section 3).

### 2. La barre d'état

De gauche à droite, comme sur les maquettes :

- « J.A.R.V.I.S », l'état de l'assistant (en veille, écoute, réflexion, parole, interaction requise, panne)
  avec sa couleur, le mot d'éveil actif ou non, le modèle local en service ;
- le nombre de projets, le nombre de sessions Claude Code ouvertes, la dépense cloud du mois sur son plafond
  (ADR 0020), la date et l'heure ;
- l'accès aux réglages, puis les trois boutons de la fenêtre.

Une information dont le service manque dans un hôte n'est pas montrée (pas de valeur inventée).

### 3. La place de l'orbe

- La vue a un conteneur pour l'orbe, dans l'en-tête du panneau central, à gauche du titre. Sur « Tous les
  projets » et « À traiter », qui n'ont pas cet en-tête, le conteneur est à gauche de leur bandeau.
- Tant que la fenêtre de la vue est ouverte et non réduite, **l'orbe flottante est cachée** et l'orbe est
  dessinée dans ce conteneur : même état, même badge, même qualité (ADR 0011), mêmes gestes (ADR 0027).
- Quand la vue est fermée ou réduite, l'orbe flottante revient, à sa place et seulement si l'utilisateur ne
  l'avait pas cachée lui-même. Cacher l'orbe pour la vue ne change pas son réglage « affichée ou cachée ».
- Contrats du noyau : la tranche de l'orbe déclare le composant qui la dessine (un `Type`, comme pour
  `DialogRequest`) ; la vue « retient » l'orbe par un contrat de l'hôte, qui cache la fenêtre flottante tant
  qu'elle est retenue. La vue ne référence pas la tranche de l'orbe.
- **Provisoire :** un double-clic sur l'orbe de la vue ferme la vue (le geste qui l'ouvre la referme) ; le
  clic gauche et le clic droit font ce qu'ils font sur l'orbe flottante.
- **Provisoire :** si une autre application passe devant la vue sans qu'elle soit réduite, l'orbe flottante
  ne revient pas ; le mot d'éveil et le raccourci restent disponibles.

### 4. L'habillage

Les maquettes 2, 3 et 4 de l'ADR 0026 (`design/prototypes/projects-*.html`) sont la référence : fond,
trame, panneaux à coins marqués, étiquettes, cartes. La maquette 1 (`projects-rail`) date d'avant les quatre
niveaux et ne vaut que pour le rail et le panneau. Ce que la maquette montre sans source aujourd'hui (pièce
jointe d'un message, pourcentage d'une session, favori) n'est pas construit.

### 5. Dans les hôtes

- **Windows :** fenêtre WPF sans cadre du système, avec ses bords de redimensionnement, agrandie sur la zone
  de travail ; la zone qui déplace la fenêtre est déclarée par la page (région non cliente de WebView2).
  **À vérifier sur le PC de Benoit** : le déplacement par la barre, l'ancrage, plusieurs écrans d'échelles
  différentes.
- **Web de test :** la vue garde sa surcouche ; les boutons de la fenêtre y sont simulés, et l'orbe de la
  page d'accueil est cachée tant que la vue est ouverte.
- **Mobile :** rien ne change.

## Conséquences

- `DialogRequest` gagne le choix du cadre ; le noyau gagne les contrats de la fenêtre et de l'orbe retenue.
- La tranche `Projects/View` dessine la barre d'état : elle lit l'état de l'assistant, le modèle, les
  sessions et la dépense par le noyau.
- Deux orbes ne tournent jamais en même temps : celle de la fenêtre flottante est arrêtée quand elle est
  cachée.
- Les essais de bout en bout gardent leurs sélecteurs ; ils gagnent la barre, les boutons et l'orbe retenue.
- Les captures de `design/screenshots` sont reprises en français, sur des données de démonstration proches
  des maquettes.
