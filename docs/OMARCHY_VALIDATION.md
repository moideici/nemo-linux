# Vérifications manuelles sur Omarchy

Cette liste sert de guide pour la validation finale, sur une machine Omarchy réelle (Hyprland, Wayland), avec un compte Nemo et ÉcoleDirecte. Tout se fait avec l'utilisateur, sans élévation.

## 1. Installation et lancement

- `cd packaging && makepkg -si` (paquet Arch) **ou** `scripts/install-linux.sh <dossier-publié>` (installation par script).
- Lancement par l'entrée de menu Éducation, puis par `/usr/bin/nemo-linux` (paquet) ou `~/.local/opt/nemo-linux/NemoLinux` (script).
- Vérifier l'absence d'erreur au démarrage et la présence de l'icône dans la barre des tâches.

## 2. Raccourci Hyprland

- Ajouter dans `~/.config/hypr/bindings.conf` :

  ```conf
  bind = SUPER, P, exec, nemo-linux --phiby
  bind = SUPER, J, exec, nemo-linux --jacob
  ```

- `hyprctl reload` (ou redémarrage d'Hyprland).
- Nemo déjà ouvert : le raccourci doit faire apparaître la bonne section **sans** ouvrir une seconde fenêtre.
- Nemo fermé : le raccourci doit ouvrir Nemo directement sur la section demandée.

## 3. Calculatrice de Phiby

- Onglet Phiby : bouton « Calculatrice », puis `Ctrl+K` et `Alt+K`.
- Vérifier : `12+30` → 42, `sin(30)` en DEG → 0,5 puis RAD → −0,988…, `√(2+7)` → 3, mémoire (M+, MR, MC), historique cliquable, « Copier », `Échap` ferme la fenêtre.

## 4. Jacob

- Liste des devoirs :Actualiser, sélection, statut (À faire / En cours / Reporter / Fait), déplacement dans le groupe.
- Plan, aide progressive (indice → méthode → correction après « J'ai essayé »), journal, minuteur de concentration.
- Relecture : choisir un fichier ou autoriser l'écran, lancer la relecture, lire les remarques, cocher « J'ai corrigé », « Rendre quand même » si besoin.
- « Relectures à voir » : le compteur correspond aux relectures non lues, le bouton ouvre la bonne.
- « Je suis bloqué » : la notion apparaît dans les révisions Nemo.
- Claude / ChatGPT en mode site : la fenêtre visible s'ouvre, la connexion se fait à la main, aucune demande d'accès n'est approuvée automatiquement.

## 5. Mise à jour (installation par script seulement)

- Publier un zip de test et son manifeste :

  ```bash
  scripts/make-release-manifest.sh nemo-linux-linux-x64.zip 0.1.1
  NEMO_LINUX_UPDATE_MANIFEST=file:///… # non supporté : servir le manifeste en HTTPS (par exemple python3 -m http.server)
  ```

- Réglages → Nouveautés et mise à jour → « Rechercher une mise à jour », puis « Installer la mise à jour ».
- Vérifier : téléchargement, bascule, redémarrage automatique, message « Nemo Linux est à jour ».
- Vérifier le retour arrière : un paquet volontairement cassé doit laisser l'ancienne version en place et annoncer l'échec au démarrage suivant.
- Pour une installation par paquet, vérifier que Nemo renvoie vers `yay -Syu nemo-linux-git` et ne touche pas à `/opt/nemo-linux`.

## 6. Bureau, tray et accessibilité

- Tray : ouvrir Nemo, Phiby, Jacob, puis quitter. Sans tray (autre bureau), la fermeture de la fenêtre doit quitter Nemo.
- Notifications `notify-send` : rappel de session, relecture terminée, résultat de mise à jour.
- Lecteur d'écran (Orca) : les zones Phiby, Jacob, ÉcoleDirecte et Réglages doivent être annoncées avec des noms stables.
- Clavier : `Tab` parcourt les actions, `Entrée` valide, `Échap` ferme les fenêtres secondaires.

## 7. Reprise et robustesse

- Session d'étude : interruption réseau, verrouillage du trousseau, redémarrage de l'application, reprise du parcours.
- ÉcoleDirecte : identifiants expirés, notification d'échec de synchronisation, effacement des données locales.
- Aucun secret (jeton, clé, cookie) dans le journal de diagnostic ni dans le rapport JSON.
