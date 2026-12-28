# Nemo Linux

Nemo for Linux desktops, starting with Omarchy (Arch Linux, Hyprland and Wayland).

This repository starts the Linux port as a separate desktop application. The Windows application remains at [moideici/nemo-pc](https://github.com/moideici/nemo-pc). The Linux app will reuse platform-neutral Nemo logic where that remains appropriate and will implement Linux desktop integration explicitly.

## Status

**Planning and porting foundation.** No Linux application build is published yet.

The first functional milestone is a user-level study session: launch Nemo, connect to the Nemo service, show the schedule, and start a review session. The initial milestone does not promise to lock the entire desktop or prevent a user from bypassing the application.

A first spike is in [essai-avalonia](essai-avalonia/README.md) (in French): an exercise page in a
locked full screen on X11. The current target is Linux Mint 27 Xfce, ahead of Omarchy. Session
generation through the Claude or ChatGPT websites will not be ported: a Claude routine does it.

## Direction

- Keep business rules and network contracts in shared, platform-neutral .NET code where practical.
- Build a Linux-capable UI; evaluate Avalonia before committing to the UI framework.
- Use Linux user-session conventions for configuration, secrets, autostart, notifications, logs and packaging.
- Treat focus enforcement and website blocking as separate, optional integrations.
- Validate on Omarchy and document any assumptions about Wayland, XWayland and Hyprland.

See [the porting plan](docs/PORTING_PLAN.md) for the initial architecture and milestones.

## L'application (`nemo-revision`)

Premier palier : relier le PC, lire le planning, et ouvrir la séance à l'heure, avec ou sans
blocage. Les règles (quand verrouiller, quand libérer) sont celles de la version Windows : le cœur
C# est copié de `nemo-pc` dans `coeur/`.

### Installer

```bash
scripts/construire-deb.sh                      # demande le SDK .NET 9
sudo apt install ./dist/nemo-revision_*.deb
```

La CI construit aussi ce paquet (artefact `nemo-revision-deb`). Le paquet et la commande
s'appellent `nemo-revision`, car `nemo` est le gestionnaire de fichiers de Mint.

### Premier essai

Lance `nemo-revision --dev` : **Ctrl+Alt+Maj+Q** lève alors le verrou, au cas où quelque chose se
passe mal sur ton PC. Sans `--dev`, cette combinaison n'existe pas. Relie le PC avec l'adresse du
serveur et le jeton de ton profil, puis coche « Démarrer Nemo avec la session ».

Le blocage est **le réglage du profil**, le même que sur le site et le téléphone.

### EcoleDirecte

EcoleDirecte refuse le serveur Nemo : c'est le PC qui lit ton compte (bouton **EcoleDirecte**) et
envoie l'emploi du temps, les devoirs et les notes à ton serveur, comme sous Windows. Sans cette
lecture, le planning devient « non fiable » et rien ne se verrouille tout seul. Identifiants chiffrés
sur le PC, jamais envoyés au serveur ; question de sécurité posée à toi, un seul essai ; pause de
12 h si EcoleDirecte refuse. Essayé avec un faux service seulement, **jamais avec un vrai compte**.

### Depuis le site

Le site voit ce PC (« connecté »), l'interrupteur et la pause s'appliquent en quelques secondes, et
« Commencer sur le PC » ouvre la séance, avec ou sans blocage. Il faut qu'une séance soit prête côté
serveur (la routine l'écrit) : ce PC n'en génère aucune.

### Concentration (blocage des sites)

Pendant les créneaux « maison » réglés sur la page Concentration du site, les sites de la liste sont
bloqués. Il faut le **second paquet**, qui installe un petit service **administrateur** :

```bash
sudo apt install ./dist/nemo-revision-blocage_*.deb
```

Il n'obéit qu'au compte qui l'a installé, n'écrit qu'un bloc marqué dans `/etc/hosts` (avec des
domaines vérifiés) et coupe le DNS chiffré des navigateurs tant qu'il bloque. Le blocage se retire
tout seul après 10 minutes sans nouvelles de l'application, à l'arrêt du service ou à la
désinstallation (`sudo apt remove nemo-revision-blocage`). Pause d'urgence : 5 minutes, comptée avec
les sorties d'urgence. Un Firefox qui a déjà un fichier de stratégies n'est pas modifié.

**Limites de temps** par jour (réglées sur le site) : une application épuisée est fermée, un site épuisé
est bloqué. **Mode école** (case à cocher sur ce PC) : pendant les créneaux « école », les applications
hors liste sont fermées, comme avec la croix — celles qui demandent à enregistrer restent ouvertes.
Le bureau Xfce, l'accessibilité et Nemo ne sont jamais fermés.

### Autour des séances

- **Réserve hors ligne** : une séance de 20 minutes est gardée d'avance (demandée au serveur sans IA).
- **Jacob** (devoirs) : la page et le moteur de Windows. Pour l'aide par IA, colle une **clé d'API
  Claude ou Gemini** (bouton « Connecter une IA ») ; elle reste chiffrée sur ce PC et l'usage est
  facturé par le fournisseur. Pas repris : passer par les sites de Claude ou ChatGPT, lire l'écran,
  le presse-papiers ou un dossier, modifier des fichiers, se coller au bord de l'écran.
- **Calculatrice**.

Pas repris de Windows : Phiby (l'assistant qui agit sur le PC), les thèmes et la mise à jour en un clic.

### Ce qui libère le PC

- la fin de la séance **confirmée par le serveur** ;
- l'heure de fin du créneau (30 minutes au plus) ;
- la sortie d'urgence : 5 minutes, deux fois par jour.
- la même séance **faite sur un autre appareil** et confirmée par le serveur (vu en 30 s) ;
- un composant web qui ne démarre pas en 20 secondes (il n'y aurait rien à montrer).

Une page **injoignable** ne libère pas : elle est redemandée jusqu'au retour du réseau. Et si
l'application se fige, ou si un verrou dépasse son heure, un fil indépendant l'arrête : le clavier
et l'écran sont rendus.

### Limites

- Le blocage gêne la distraction, il n'est pas inviolable : une console (Ctrl+Alt+F1), la
  déconnexion le contournent. Une application tuée pendant un verrou est relancée (trois fois au
  plus) et la séance reprend dans le même créneau.
- Session **X11** (Xfce de Mint). Wayland n'est pas pris en charge.
- Le jeton est chiffré avec une clé rangée à côté, lisible du seul compte : cela ne protège pas
  d'un programme lancé par ce compte.
- Pas encore là : Phiby, les fiches, les réglages détaillés de la version Windows.
- Jacob n'a pas été essayé avec une vraie clé d'IA, ni avec un vrai compte EcoleDirecte.
- Pas encore essayé sur un vrai Mint 27, avec deux écrans, ni après une mise en veille.

### Développer

```bash
dotnet test tests/NemoRevision.Tests
scripts/synchroniser-coeur.sh ../nemo-pc       # reprendre le cœur après un changement
```
