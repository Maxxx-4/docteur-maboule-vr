# Docteur Maboule VR

Adaptation en réalité mixte du jeu d'adresse *Docteur Maboule* (Operation), développée de zéro sous **Unity 6000.3.24** pour le **Meta Quest 3**. Projet de groupe du cours de VR (équipe de 3 : Maxence, Jeanne et Octave).

## Principe du jeu

Le joueur est un chirurgien. Avec une pince tenue à la main, il retire du patient 8 objets loufoques (cœur brisé, pomme, poisson, croissant, os, donut, clé à molette, étoile de mer). Si la pince, ou l'objet qu'elle tient, touche le bord d'une cavité : buzzer, lumière rouge qui clignote, vibration de la manette et une erreur de plus. Trop d'erreurs ou temps écoulé = défaite ; toutes les pièces retirées = victoire. Bonus : lancer les objets retirés dans un panier.

## Comment jouer

1. Au lancement, un panneau des règles apparaît devant le joueur : choix du niveau (FACILE / MOYEN / DIFFICILE) et réglage de la hauteur de la table (TABLE − / TABLE +).
2. **LANCER** : la partie démarre en réalité mixte, la table apparaît devant le joueur dans sa vraie pièce.
3. **Grip** pour prendre la pince, **gâchette** pour pincer un objet, relâcher la gâchette pour le lâcher ou le lancer.
4. Fin de partie : bouton **REJOUER** sur le tableau des scores, ou bouton **A / X** de la manette.

## Fonctionnalités

Périmètre de base :

- [x] Pince attrapée avec la manette, mâchoires animées qui se ferment avec la gâchette
- [x] Patient avec 8 objets à retirer
- [x] Buzzer, lumière rouge et vibration au contact du bord
- [x] Score et chrono
- [x] Écran de fin avec bouton pour recommencer
- [x] Jeu fluide sur le Quest 3
- [x] Réalité mixte (passthrough, table placée devant le joueur, hauteur réglable)

Bonus :

- [x] Trois niveaux de difficulté (temps, erreurs autorisées et taille des pièces calculée automatiquement)
- [x] Panier pour lancer les objets retirés (+50 points)
- [x] Classement Top 10 sauvegardé dans le casque

## Score

- 100 points par objet retiré, 50 points par objet lancé dans le panier
- En cas de victoire : + 5 points par seconde restante, − 50 points par erreur

| Niveau | Temps | Erreurs autorisées | Pièces |
|---|---|---|---|
| Facile | 4 min | 3 | taille d'origine |
| Moyen | 3 min | 3 | agrandies |
| Difficile | 2 min 30 | 2 | presque collées au bord (3 mm de jeu) |

## Concepts de VR utilisés

Saisie d'objets et interactions avec les manettes, retour haptique, suivi de la tête et de la caméra, interactions par collisions (triggers), interface en espace 3D, réalité mixte avec passthrough. Le projet s'appuie sur le template VR d'Unity et le parcours Unity Learn *VR Development*.

## Technique

- **XR Interaction Toolkit 3.3.2** : XR Origin, saisie de la pince, interfaces, simulateur pour tester sans casque
- **OpenXR** + **Unity OpenXR: Meta** + **AR Foundation** : support du Quest 3 et passthrough
- **URP** pour le rendu
- Sons générés par le code (aucun fichier audio)

Structure : une scène (`Assets/Scenes/Operation.unity`), les scripts dans `Assets/Scripts`, les modèles 3D dans `Assets/Models` et les prefabs dans `Assets/Prefabs`.

## Gestion de projet

- Planning Notion : https://app.notion.com/p/Docteur-Maboule-en-VR-40d15aa0a059806e8acbf9464e5dc1ce
- Rendu final : **1er décembre 2026**

## Équipe

Maxence Périnel, Jeanne Nicolas, Octave Goudon
