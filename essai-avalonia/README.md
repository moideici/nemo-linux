# Essai Avalonia : une page d'exercice en plein écran verrouillé

Essai jetable qui répond à une question : Avalonia suffit-il pour le verrou de Nemo sous
Linux Mint Xfce (session X11) ? Ce n'est pas l'application.

```sh
./nemo-essai "<lien d'un exercice>"              # verrou, 3 minutes
./nemo-essai "<lien d'un exercice>" --minutes 1  # 1 à 30
./nemo-essai "<lien d'un exercice>" --fenetre    # la même page, sans verrou
```

Bibliothèques nécessaires : `sudo apt install libwebkit2gtk-4.1-0 libgtk-3-0`.
Construire : `dotnet publish -c Release -r linux-x64 --self-contained` (SDK .NET 9).

**Sorties** : fin de l'exercice, temps écoulé, **Ctrl+Alt+Maj+Q**, et une coupure de sûreté
15 secondes après la fin prévue. Répondre à un vrai exercice enregistre le résultat.

## Résultats (Ubuntu 24.04, écran virtuel, Xfwm4)

| Vérifié | Résultat |
|---|---|
| Page d'exercice du serveur `nemo-https` (lancé en local), plein écran | affichée |
| Réponses à la souris, puis levée du verrou à la fin | oui |
| Saisie au clavier avec accents, verrou actif | oui |
| Alt+F4, Alt+Tab, Super, changement de bureau, Ctrl+Échap, Alt+Espace | sans effet |
| Fenêtre lancée par-dessus | reste derrière |
| Sortie d'urgence, fin du temps | verrou levé |

**Non vérifié** : vraie machine Mint 27, deux écrans (impossible à simuler ici), pavé tactile et
ses gestes, Ctrl+Alt+F1 (consoles), veille et reprise, mise à l'échelle, saisie par méthode
d'entrée (IBus), page hors ligne.

## Ce que l'essai a appris

- **Le clavier se capture depuis GTK** (`gdk_seat_grab`). Capturé depuis une autre connexion X
  (`XGrabKeyboard` à part), rien n'arrivait à la page.
- La sortie d'urgence lit le clavier directement (`XQueryKeymap`) : elle marche quel que soit
  le focus.
- Fermer la fenêtre qui porte la page laisse une exception (`WebViewDispatcher` annulé) :
  l'essai quitte directement. **À résoudre** avant la vraie application.
- Avalonia n'annonce pour WebKitGTK que le mode « fenêtre de dialogue »
  (`SupportedScenarios = NativeDialog`), alors que l'intégration dans la fenêtre a marché ici.
  **Risque** à garder en tête aux mises à jour.

La génération de séances par les sites de Claude ou ChatGPT n'est pas portée : une routine
Claude s'en charge.
